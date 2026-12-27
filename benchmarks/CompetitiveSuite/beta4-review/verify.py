"""Check the published release comparisons without running benchmarks."""
import csv
from collections import defaultdict
import math
from pathlib import Path
import statistics as st

assert __debug__
review = Path(__file__).resolve().parent
suite = review.parent
phase = suite / "v3/data"


def read(path):
    with path.open() as stream:
        return list(csv.DictReader(stream))


def close(a, b):
    assert math.isclose(float(a), float(b), rel_tol=1e-10), (a, b)


def historical():
    panel = read(suite / "v2/evidence/check.csv")
    assert len(panel) == 320
    expected = {"Double": 1704, "Decimal": 2446, "DR64Best": 7123, "DR64Binary": 7123,
                "DR128Best": 8192, "DR128Binary": 8192, "RationalsRaw": 8192, "PeterRaw": 8192}
    for method, count in expected.items():
        rows = [r for r in panel if r["method"] == method and r["op"] != "Create"]
        assert len(rows) == 32 and all(r["tol12"] == r["n"] == "256" for r in rows)
        assert sum(int(r["exact"]) for r in rows) == count
    for series, summary in (("scalar", "operators"), ("two", "operators2")):
        row, = [r for r in read(phase / (summary + ".csv"))
                if (r["type"], r["shape"], r["op"]) == ("DR128Binary", "Dyadic", "Divide")]
        for v, column in (("3", "b3"), ("4", "median")):
            times = [float(r["ns"])/int(r["operations"]) for r in read(phase / (series + v + ".csv"))
                     if (r["type"], r["shape"], r["op"]) == ("DR128Binary", "Dyadic", "Divide")]
            assert len(times) == 5
            close(st.median(times), row[column])
        print(series, round(100*(float(row["median"])/float(row["b3"])-1), 2), "%")
    for folder in ("steady", "cleanBatch", "basic", "controls", "control2", "tieroff"):
        source = defaultdict(list)
        path = phase / folder
        for v in ("b3", "b4"):
            for i in range(3):
                files = list(path.glob(f"{v}-A*-{i}.csv"))
                assert len(files) == 1
                for shape, method, op, _, n, factor, elapsed, traffic in csv.reader(files[0].open()):
                    size = int(n)*int(factor)
                    source[shape, method, op, v, i].append((float(elapsed)/size, float(traffic)/size))
        for r in read(path / "pairs.csv"):
            ratios = []
            key = r["shape"], r["type"], r["op"]
            for i in range(3):
                a, b = [source[*key, v, i] for v in ("b3", "b4")]
                assert len(a) == len(b) == 5
                ratios.append(st.median(x for x, _ in a)/st.median(x for x, _ in b))
                close(ratios[-1], r[f"r{i+1}"])
            close(st.geometric_mean(ratios), r["speedup"])
        for r in read(path / "metrics.csv"):
            values = [pair for i in range(3) for pair in source[r["shape"], r["type"], r["op"], r["version"], i]]
            close(st.median(x for x, _ in values), r["median"])
            close(st.median(b for _, b in values), r["bytes"])
    grid = {(r["id"], r["width"]): r for r in read(phase/"map.csv") if r["policy"] == "BestFraction"}
    assert len(grid) == 608
    assert sum(all(float(grid[i, "128"][k]) < float(grid[i, "64"][k]) for k in ("full", "traffic", "error"))
               for i, width in grid if width == "64") == 70
    print("PASS historical operator, paired time, allocation and width checks")


def review_data():
    fields = "block mask jit method shape op".split()
    main = ("DR128Binary", "Dyadic", "Divide")

    def key(r):
        return tuple(r[k] for k in fields)

    def uid(r):
        return (*key(r), r["pair"], r["version"])

    samples = defaultdict(list)
    for r in read(review/"samples.csv"):
        n = int(r["operations"])
        assert n > 0 and n % 256 == 0
        close(float(r["ns"])/n, r["ns_op"])
        if r["stage"] == "Actual":
            samples[uid(r)].append(float(r["ns_op"]))
    medians, hashes, words = {}, {}, {}
    transitions = set()
    for r in read(review/"processes.csv"):
        u = uid(r)
        assert u not in medians
        x = samples[u]
        assert len(x) == int(r["n"]) == (5 if u[0] == "short" else 12)
        assert r["actual_mask"] == r["mask"] and float(r["B_op"]) == 0
        assert all(int(r[f"Gen{i}"]) == 0 for i in range(3))
        assert int(r["setup_work_ms"]) >= {"short": 0, "warm": 1200, "confirmation": 6000}[u[0]]
        assert hashes.setdefault(r["version"], r["dll_sha256"]) == r["dll_sha256"]
        record = r["input_sha256"], r["words_sha256"], r["priority"]
        assert words.setdefault(key(r)[3:], record) == record
        m = medians[u] = st.median(x)
        for column, value in (("median", m), ("mean", st.mean(x)), ("MAD", st.median(abs(t-m) for t in x)),
                              ("SD", st.stdev(x)), ("p95_iteration_means", sorted(x)[math.ceil(.95*len(x))-1])):
            close(value, r[column])
        if max(x) > 2*min(x):
            transitions.add(key(r))
    assert len(set(hashes.values())) == 2 and len(words) == 8 and samples.keys() == medians.keys()
    pairs = read(review/"pairs.csv")
    assert len(pairs)*2 == len(medians)
    seen = set()
    for r in pairs:
        k = (*key(r), r["pair"])
        assert k not in seen
        seen.add(k)
        for v in ("b3", "b4"):
            close(r[v], medians[*k, v])
        close(r["ratio"], float(r["b4"])/float(r["b3"]))
        close(r["speedup"], 1/float(r["ratio"]))
    outcomes = {}
    for r in read(review/"summary.csv"):
        k = key(r)
        assert k not in outcomes
        n = int(r["pairs"])
        times = [[medians[*k, str(i+1), v] for i in range(n)] for v in ("b3", "b4")]
        logs = [math.log(b/a) for a, b in zip(*times)]
        center = st.mean(logs)
        close(math.exp(center), r["ratio"])
        close(math.exp(-center), r["speedup"])
        status = "diagnostic"
        for j, data in enumerate(times, 3):
            close(st.median(data), r[f"median{j}"])
            if n > 1:
                close(st.stdev(data), r[f"sd{j}"])
        if n > 1:
            h = {3: 4.302653, 5: 2.776445, 10: 2.262157}[n]*st.stdev(logs)/math.sqrt(n)
            lo, hi = math.exp(center-h), math.exp(center+h)
            close(lo, r["lower"])
            close(hi, r["upper"])
            if k[0] != "short":
                limit = 1.05 if k[3:] == main else 1.10
                status = "PASS" if hi <= limit else "REGRESSION" if lo > limit else "INCONCLUSIVE"
                if k in transitions:
                    status = "INCONCLUSIVE"
        assert r["status"] == status, (k, r["status"], status)
        outcomes[k] = status
    assert set(outcomes) == {key(r) for r in pairs}
    for mask in ("4", "4,12"):
        for jit in ("A1", "A3", "A4"):
            for block in ("short", "warm"):
                case = (block, mask, jit, *main)
                count = 1 if jit != "A1" else 3 if block == "short" else 5
                assert sum(key(r) == case for r in pairs) == count
        status = outcomes["warm", mask, "A1", *main]
        extra = ("confirmation", mask, "A1", *main)
        assert sum(key(r) == extra for r in pairs) == (10 if status == "INCONCLUSIVE" else 0)
        print("Primary", mask, status, "confirmation", outcomes.get(extra, "not required"))
    print("PASS review consistency", len(medians), "processes")


if __name__ == "__main__":
    historical()
    review_data()
