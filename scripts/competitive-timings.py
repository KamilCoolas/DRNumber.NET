#!/usr/bin/env python3
"""Extract per-case latency and allocation from matched BenchmarkDotNet runs."""

import csv
from pathlib import Path
import re
from statistics import median
import sys

CASE = re.compile(r"^// Benchmark: (\w+)(?:<DRNumber(64|128), [^>]+>)?\.(\w+):")
PARAMETER = re.compile(r"\[(\w+)=([^\]]+)\]")
SAMPLE = re.compile(r"^WorkloadResult\s+\d+:\s+(\d+) op,\s+([0-9.]+) ns,")
NUMBER = re.compile(r"^([0-9.,]+)\s*(\w+)$")
FACTORS = {"ns": 1, "us": 1000, "μs": 1000, "µs": 1000, "ms": 1000000, "B": 1, "KB": 1024}
REPORT = re.compile(r"^(\w+?)(?:_DRNumber(64|128), .+_)?-report\.csv$")
PARAMETERS = ("Count", "Scenario", "Policy", "Specimen")


def amount(value):
    if value == "-":
        return 0
    count, unit = NUMBER.fullmatch(value.strip()).groups()
    return float(count.replace(",", "")) * FACTORS[unit]


def identity(group, width, method, parameters):
    if group in ("Width64", "Width128"):
        group, width = "Width", group[5:]
    return group, width or "", method, *(parameters.get(key, "") for key in PARAMETERS)


def read(directory):
    stage = Path(directory)
    observed = {}
    key = None
    for line in (stage / "run.log").read_text().splitlines():
        if line.startswith("// Benchmark: "):
            match = CASE.match(line)
            key = identity(*match.groups(), dict(PARAMETER.findall(line))) if match else None
            if key:
                observed[key] = []
        sample = SAMPLE.match(line)
        if key and sample:
            iterations, elapsed = sample.groups()
            observed[key].append(float(elapsed) / int(iterations))

    results = {}
    for report in sorted((stage / "bdn/results").glob("*-report.csv")):
        group, width = REPORT.fullmatch(report.name).groups()
        with report.open(newline="") as stream:
            for row in csv.DictReader(stream):
                key = identity(group, width, row["Method"], row)
                if not observed.get(key):
                    raise ValueError(f"No measured samples for {report.name}: {key}")
                data = observed[key]
                elapsed = median(data)
                results[key] = (elapsed, amount(row["Mean"]), amount(row["Error"]),
                    amount(row["StdDev"]), amount(row["Allocated"]), len(data), 1e9 / elapsed if elapsed > 0 else float("nan"))
    if not results:
        raise ValueError(f"No results in {stage}")
    return results, observed


root = Path(sys.argv[1])
accuracy = {(r["task"], r["method"]): r["status"] for r in
            csv.DictReader((root / "competitive-accuracy.csv").open())}
methods = {"Double": "double", "Neumaier": "neumaier", "Decimal": "decimal", "Dr64": "DR64",
           "Dr128": "DR128", "Rational": "BigInteger-rational", "Gmp": "GMP", "Quad": "binary128"}
results, samples = read(root)
for phase, suffix in (("prepared", "Prepared"), ("complete", "Full")):
    with (root / f"competitive-{phase}.csv").open("w", newline="") as stream:
        writer = csv.writer(stream, lineterminator="\n")
        writer.writerow(("method", "Scenario", "median_ns", "mean_ns", "error_ns", "stddev_ns",
                         "bytes", "samples", "tasks_per_second"))
        for (_, _, name, _, task, _, _), values in sorted(results.items()):
            if name.endswith(suffix) and accuracy[task, methods[name.removesuffix(suffix)]] == "finite":
                writer.writerow((name, task, *(f"{value:.3f}" for value in values)))

with (root / "competitive-samples.csv").open("w", newline="") as stream:
    writer = csv.writer(stream, lineterminator="\n")
    writer.writerow(("task", "method", "phase", "iteration", "ns_per_operation"))
    for (_, _, name, _, task, _, _), values in sorted(samples.items()):
        phase, suffix = ("prepared", "Prepared") if name.endswith("Prepared") else ("complete", "Full")
        method = methods[name.removesuffix(suffix)]
        if accuracy[task, method] == "finite":
            for iteration, value in enumerate(values, 1):
                writer.writerow((task, method, phase, iteration, value))
