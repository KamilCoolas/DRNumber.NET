"""Linux release review. Preserve all BDN logs locally, export portable CSVs only."""
import csv
import hashlib
import json
import math
import os
import re
from pathlib import Path
import statistics as st
import subprocess as sp
import sys

assert __debug__
here = Path(__file__).resolve().parent
suite = Path("benchmarks/CompetitiveSuite")
base = "ebd8dbf8718da282450f14adfe74437face9ac80"
dest = Path(sys.argv[1]).resolve()
cpu = int(sys.argv[2])
siblings = (Path(f"/sys/devices/system/cpu/cpu{cpu}/topology/thread_siblings_list")
            .read_text().strip())
assert len(siblings.split(",")) == 2 and cpu in map(int, siblings.split(","))
assert set(map(int, siblings.split(","))) <= os.sched_getaffinity(0)
masks = [str(cpu), siblings]
cases = ["DR128Binary Dyadic Divide", "DR128Best Dyadic Divide", "DR64Binary Dyadic Divide",
         "DR128Binary Repeated Add", "DR64Best Small Add", "DR128Best Large Divide",
         "DR128Binary Small Divide", "DR128Binary Large Divide"]
env = {k: v for k, v in os.environ.items() if not k.upper().startswith(("COMPLUS_", "DOTNET_"))
       or k in ("DOTNET_ROOT", "DOTNET_CLI_HOME", "DOTNET_NOLOGO", "DOTNET_CLI_TELEMETRY_OPTOUT")}
env.update(BuildInParallel="false", LC_ALL="C", DOTNET_CLI_UI_LANGUAGE="en-US")
settings = {"A1": {}, "A3": {"DOTNET_TieredCompilation": "1", "DOTNET_TieredPGO": "0"},
            "A4": {"DOTNET_TieredCompilation": "0"}}
exe = Path("bin/Release/net10.0/CompetitiveSuite.dll")
roots, hashes, checks = {}, {}, {}


def run(args, cwd, out, **extra):
    with out.open("w") as log:
        sp.run(args, cwd=cwd, env={**env, **extra}, stdout=log, stderr=sp.STDOUT, check=True)


def save(name, fields, rows):
    with (dest / (name + ".csv")).open("w") as f:
        writer = csv.writer(f, lineterminator="\n")
        writer.writerow(fields.split())
        writer.writerows(rows)


def prepare(v):
    env["RestoreSources"] = os.getenv("RestoreSources", "https://api.nuget.org/v3/index.json")
    env["NUGET_PACKAGES"] = str(dest/v/"cache")
    root = dest / v
    root.mkdir()
    for ref, paths in [("HEAD", [str(suite), "benchmarks/DRNumber.Benchmarks", "tests",
                                 "global.json", "Directory.Build.props", "DRNumber.NET.slnx"]),
                       (base if v == "b3" else "HEAD", ["src", "LICENSE", "CHANGELOG.md", "README.md"])]:
        sp.run(["tar", "-x", "-C", root], check=True,
               input=sp.check_output(["git", "archive", ref, *paths]))
    work = roots[v] = root / suite
    source = work / "Program.cs"
    code = source.read_text().replace("[GlobalSetup]", "")
    code = code.replace('if (args is ["check-scalar"])',
                        'if (args is ["startup"]) { Operators.Startup(); return; }\nif (args is ["check-scalar"])')
    code += "\n" + (here / "Probe.csx").read_text() + "\npublic partial class Operators\n{\n"
    for m in sorted({c.split()[0] for c in cases}):
        code += f'    [GlobalSetup(Target = "{m}")] public void Start{m}() => Prepare("{m}", {m});\n'
    source.write_text(code + "}\n")
    run(["dotnet", "build", "-c", "Release", "-m:1"], work, root / "build.log")
    dll = work / exe.parent / "DRNumber.dll"
    # BDN overrides ArtifactsPath on its generated build. Reference the exact
    # Release DLL so the child cannot rebuild the library with different PDB paths.
    project = work / "CompetitiveSuite.csproj"
    product = root / "src/DRNumber/bin/Release/net10.0/DRNumber.dll"
    assert product.read_bytes() == dll.read_bytes()
    run(["dotnet", "pack", "src/DRNumber", "--no-build", "-c", "Release", "-o", root/"feed"], root, root/"pack.log")
    # Use a private, initially empty package directory for each build.
    env["NUGET_PACKAGES"] = str(root/"cache")
    env["RestoreSources"] = str(root/"feed") + ";" + os.getenv("RestoreSources", "https://api.nuget.org/v3/index.json")
    project.write_text(project.read_text().replace(
        '<ProjectReference Include="../../src/DRNumber/DRNumber.csproj" />',
        f'<PackageReference Include="DRNumber.NET" Version="[0.9.0-beta.{v[-1]}]" />'))
    run(["dotnet", "build", "-c", "Release", "-m:1"], work, root / "pinned.log")
    hashes[v] = hashlib.sha256(dll.read_bytes()).hexdigest().upper()
    run(["dotnet", exe, "check-scalar"], work, root / "accuracy.csv")
    run(["dotnet", exe, "--list", "flat"], work, root / "list.txt")
    for c in cases:
        assert "Operators." + c.split()[0] in (root / "list.txt").read_text()
    return hashlib.sha256(source.read_bytes()).hexdigest()


def validate(folder, v, mask, warm, selected):
    lines = [s.split(" ", 10) for s in (folder / "run.log").read_text().splitlines()
             if s.startswith("REVIEW ")]
    assert sorted(" ".join(row[1:4]) for row in lines) == sorted(selected), lines
    for row in lines:
        _, method, shape, op, affinity, priority, ms, inputs, words, dll, path = row
        key = " ".join((method, shape, op))
        assert mask == affinity and dll == hashes[v] and int(ms) >= 1200 * warm
        assert Path(path).is_relative_to(roots[v]) and Path(path).name == "DRNumber.dll"
        assert checks.setdefault(key, (priority, inputs, words)) == (priority, inputs, words)
    return {tuple(row[1:4]): row[4:10] for row in lines}


def launch(block, mask, jit, pair, v, selected):
    warm = block in ("warm", "confirmation")
    folder = dest / f"{block}-{mask}-{jit}-{pair}-{v}"
    folder.mkdir()
    filters = ["*Operators." + "*".join(c.split()) + "*" for c in selected]
    print(folder.name, flush=True)
    env["NUGET_PACKAGES"] = str(dest/v/"cache")
    env["RestoreSources"] = str(dest/v/"feed") + ";" + os.getenv("RestoreSources", "https://api.nuget.org/v3/index.json")
    run(["taskset", "-c", mask, "dotnet", exe, "--filter", *filters,
         "--iterationTime", "160" if warm else "12", "--iterationCount", "12" if warm else "5",
         "--warmupCount", "6" if warm else "4", "--launchCount", "1", "--unrollFactor", "1",
         "--noOverheadEvaluation", "--outliers", "DontRemove", "--exporters", "json",
         "--artifacts", folder], roots[v], folder / "run.log", REVIEW_WARM=str(int(warm)),
        REVIEW_CONFIRM=str(int(block == "confirmation")), **settings[jit])
    receipts = validate(folder, v, mask, warm, selected)
    report = json.loads(next((folder / "results").glob("*.json")).read_text())
    actual = {}
    for item in report["Benchmarks"]:
        params = dict(s.split("=") for s in item["Parameters"].split("&"))
        key = item["Method"], params["Shape"], params["Operation"]
        assert key not in actual
        uid = [block, mask, jit, pair, v, *key]
        values = []
        for m in item["Measurements"]:
            if m["IterationMode"] != "Workload":
                continue
            stage, ops, ns = m["IterationStage"], m["Operations"], m["Nanoseconds"]
            assert ops % 256 == 0
            samples.append([*uid, stage, m["IterationIndex"], ops, ns, ns / ops])
            if stage == "Actual":
                values.append(ns / ops)
        assert len(values) == (12 if warm else 5)
        if warm and max(values) > 2 * min(values):
            transitions.add((block, mask, jit, key))
        med = st.median(values)
        mem = item["Memory"]
        assert mem["BytesAllocatedPerOperation"] == 0
        actual[key] = med
        processes.append([*uid, len(values), med, st.mean(values),
                          st.median(abs(x-med) for x in values), st.stdev(values),
                          sorted(values)[math.ceil(.95*len(values))-1], mem["BytesAllocatedPerOperation"],
                          *[mem[f"Gen{i}Collections"] for i in range(3)], *receipts[key]])
    assert sorted(" ".join(k) for k in actual) == sorted(selected)
    return actual


def series(block, mask, jit, n):
    results = {}
    for pair in range(1, n+1):
        selected = cases if block in ("warm", "confirmation") and jit == "A1" and pair <= 3 else cases[:1]
        order = ["b3", "b4"] if pair % 2 else ["b4", "b3"]
        for v in order:
            medians = launch(block, mask, jit, pair, v, selected)
            for k, med in medians.items():
                results.setdefault(k, {"b3": [], "b4": []})[v].append(med)
            save("samples", identity + " stage iteration operations ns ns_op", samples)
            save("processes", identity + " n median mean MAD SD p95_iteration_means B_op Gen0 Gen1 Gen2 "
                 "actual_mask priority setup_work_ms input_sha256 words_sha256 dll_sha256", processes)
    decision = None
    for k, values in results.items():
        a, b = values["b3"], values["b4"]
        logs = []
        for i, (x, y) in enumerate(zip(a, b, strict=True), 1):
            pairs.append([block, mask, jit, *k, i, x, y, y/x, x/y])
            logs.append(math.log(y/x))
        count = len(logs)
        center = st.mean(logs)
        low = high = sd3 = sd4 = "NA"
        status = "diagnostic"
        if count > 1:
            sd3, sd4 = st.stdev(a), st.stdev(b)
            delta = {3: 4.302653, 5: 2.776445, 10: 2.262157}[count]*st.stdev(logs)/math.sqrt(count)
            low, high = math.exp(center-delta), math.exp(center+delta)
            if block != "short":
                main = " ".join(k) == cases[0]
                cutoff = 1.05 if main else 1.10
                status = "PASS" if high <= cutoff else "REGRESSION" if low > cutoff else "INCONCLUSIVE"
                if (block, mask, jit, k) in transitions:
                    status = "INCONCLUSIVE"
                if main:
                    decision = status
        summaries.append([block, mask, jit, *k, count, st.median(a), st.median(b), sd3, sd4,
                          math.exp(center), low, high, math.exp(-center), status])
    fields = "block mask jit method shape op "
    save("pairs", fields + "pair b3 b4 ratio speedup", pairs)
    save("summary", fields + "pairs median3 median4 sd3 sd4 ratio lower upper speedup status", summaries)
    return decision


dest.mkdir()
run(["dotnet", "--info"], Path.cwd(), dest / "dotnet.txt")
run(["lscpu"], Path.cwd(), dest / "cpu.txt")
run(["lscpu", "-e=CPU,CORE,SOCKET,ONLINE"], Path.cwd(), dest / "topology.txt")
(dest / "governor.txt").write_text(Path(f"/sys/devices/system/cpu/cpu{cpu}/cpufreq/scaling_governor").read_text())
assert prepare("b3") == prepare("b4")
assert (dest/"b3/accuracy.csv").read_bytes() == (dest/"b4/accuracy.csv").read_bytes()
identity = "block mask jit pair version method shape op"
transitions = set()
samples, processes, pairs, summaries, startup = [], [], [], [], []
for mask in masks:
    series("short", mask, "A1", 3)
    if series("warm", mask, "A1", 5) == "INCONCLUSIVE":
        series("confirmation", mask, "A1", 10)
for mask in masks:
    for jit, options in settings.items():
        if jit != "A1":
            for block in ("short", "warm"):
                series(block, mask, jit, 1)
        for v in roots:
            folder = dest / f"startup-{mask}-{jit}-{v}"
            folder.mkdir()
            cmd = ["taskset", "-c", mask, "dotnet", exe, "startup"]
            run(cmd, roots[v], folder/"run.log", **options)
            validate(folder, v, mask, False, cases[:1])
            for row in csv.reader((folder/"run.log").read_text().splitlines()[:-1]):
                i, ops, ns = row
                startup.append([mask, jit, v, i, ops, ns, float(ns)/int(ops)])
            run(cmd, roots[v], folder/"code.log", DOTNET_JitDisasm="DRNumber.DRNumber128:*Divide* Operators:Run", **options)
save("startup", "mask jit version interval operations ns ns_op", startup)

code_sizes = []
for folder in sorted(dest.glob("startup-*-b?")):
    _, mask, jit, version = folder.name.split("-")
    listing = (folder/"code.log").read_text()
    pattern = (r"; Assembly listing for method ([^\n]+) \(([^()\n]+)\)\n"
               r"(?:(?!; Assembly listing).)*?; Total bytes of code (\d+)")
    for method, tier, size in re.findall(pattern, listing, re.S):
        code_sizes.append([mask, jit, version, method, tier, size])
save("jit", "mask jit version method tier bytes", code_sizes)
