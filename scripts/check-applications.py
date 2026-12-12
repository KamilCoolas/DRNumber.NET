#!/usr/bin/env python3
"""Verify the application panel and regenerate accuracy/payload Pareto projections."""
import argparse
import csv
from fractions import Fraction
import hashlib
from pathlib import Path
from statistics import median

root = Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--evidence", type=Path, default=root / "docs/benchmarks/applications")
parser.add_argument("--write", action="store_true", help="regenerate projections and checksums from a completed run")
args = parser.parse_args()
evidence = args.evidence
methods = {"double", "neumaier", "decimal", "DR64", "DR128", "BigInteger-rational", "Rationals", "ERational", "GMP", "binary128"}
tasks = {"shared-sum": 64, "changing-sum": 16}
phases = {"prepared", "complete"}


def read(file):
    with (evidence / file).open(newline="", encoding="utf-8") as stream:
        return list(csv.DictReader(stream))


def key(row):
    return row["task"], row["method"], row["phase"]


def require(condition, description):
    if not condition:
        raise SystemExit(description)


accuracy_rows = read("accuracy.csv")
accuracy = {(row["task"], row["method"]): row for row in accuracy_rows}
require(len(accuracy_rows) == len(accuracy) == len(tasks) * len(methods), "Unexpected accuracy row count.")
for task, count in tasks.items():
    expected = sum((Fraction((-1 if i % 5 == 0 else 1) * (2 * i + 1),
                             1009 if task == "shared-sum" else 1009 + i * 6) for i in range(count)), Fraction())
    for method in methods:
        row = accuracy[task, method]
        observed = Fraction(row["observed"])
        error = abs(observed - expected)
        normalized = error / max(1, abs(expected))
        require(Fraction(row["reference"]) == expected, f"{task}: independent reference mismatch.")
        require(Fraction(row["absolute_error"]) == error and Fraction(row["normalized_error"]) == normalized and
                Fraction(row["relative_error"]) == error / abs(expected), f"{task}, {method}: inconsistent errors.")
        require(int(row["active_operands"]) == count and
                sum(int(row[column]) for column in ("exact_operands", "rounded_operands", "unsupported_operands")) == count,
                f"{task}, {method}: inconsistent active slots.")
        require(row["status"] == "finite" and row["exact_result"] == str(observed == expected) and
                row["tolerance_1e_12"] == str(normalized <= Fraction(1, 10**12)), f"{task}, {method}: inconsistent eligibility.")
        if method in {"BigInteger-rational", "Rationals", "ERational", "GMP"}:
            require(observed == expected and int(row["exact_operands"]) == count, f"{task}, {method}: inexact.")

timings = read("timings.csv")
samples = {}
for row in read("samples.csv"):
    values = samples.setdefault(key(row), [])
    require(int(row["retained_iteration"]) == len(values) + 1, "Missing or duplicate timing sample.")
    values.append(float(row["ns_per_task"]))

keys = {(task, method, phase) for task in tasks for method in methods for phase in phases}
require(len(timings) == len(keys) and {key(row) for row in timings} == keys and set(samples) == keys,
        "Missing or duplicate timing keys.")

for row in timings:
    values = samples[key(row)]
    observed_median = float(row["median_ns"])
    require(len(values) == int(float(row["samples"])) and all(value > 0 for value in values) and
            abs(median(values) - observed_median) <= 0.000501, f"{key(row)}: invalid timing samples.")

memory = read("memory.csv")
require(len(memory) == 4 and {(row["task"], row["method"]) for row in memory} ==
        {(task, method) for task in tasks for method in ("GMP", "binary128")}, "Invalid native memory evidence.")
for row in memory:
    for phase in phases:
        require(int(row[f"{phase}_native_allocation_bytes"]) >= int(row[f"{phase}_native_peak_extra_bytes"]) >= 0,
                "Invalid native allocation bounds.")

retained_file = evidence / "retained-operands.csv"
if retained_file.exists():
    retained = read(retained_file.name)
    retained_keys = {(r["method"], r["shape"], int(r["count"]), int(r["process_repetition"])) for r in retained}
    expected_retained = {(method, shape, count, repetition)
                         for method in ("DR64", "DR128", "Rationals", "ERational", "BigInteger")
                         for shape in ("shared", "heterogeneous")
                         for count in (1024, 100000, 1000000) for repetition in (1, 2, 3)}
    require(len(retained) == len(expected_retained) and retained_keys == expected_retained,
            "Missing or duplicate retained-operand repetitions.")
    for row in retained:
        require(int(row["construction_allocation_bytes"]) >= int(row["array_allocation_bytes"]) >=
                int(row["element_payload_bytes"]) > 0, "Invalid retained-operand allocation bounds.")
        require(int(row["retained_delta_bytes"]) > 0, "Nonpositive retained-operand heap delta.")
    print(f"PASS {len(retained)} retained-operand records")

projection = ["task,phase,metric,method,median_ns,metric_value"]
for task in sorted(tasks):
    for phase in sorted(phases):
        for metric in ("normalized_error", "operand_payload_bytes"):
            points = []
            for row in timings:
                if (row["task"], row["phase"]) != (task, phase):
                    continue
                measurement = accuracy[task, row["method"]]
                if measurement["tolerance_1e_12"] == "True" and measurement[metric]:
                    points.append((Fraction(row["median_ns"]), Fraction(measurement[metric]), row["method"], row["median_ns"]))
            for latency, value, method, reported in sorted(points):
                if not any(x <= latency and y <= value and (x, y) != (latency, value) for x, y, *_ in points):
                    projection.append(f"{task},{phase},{metric},{method},{reported},{value}")

projection_text = "\n".join(projection) + "\n"
if args.write:
    (evidence / "projections.csv").write_text(projection_text, encoding="utf-8")
else:
    require((evidence / "projections.csv").read_text(encoding="utf-8") == projection_text, "Stale Pareto projections.")

files = sorted(file for file in evidence.glob("*.csv"))
checksum = "".join(f"{hashlib.sha256(file.read_bytes()).hexdigest()}  {file.name}\n" for file in files)
if args.write:
    (evidence / "checksums.sha256").write_text(checksum, encoding="utf-8")
else:
    require((evidence / "checksums.sha256").read_text(encoding="utf-8") == checksum, "Application evidence checksum mismatch.")
print(f"PASS {len(accuracy)} accuracy rows, {len(timings)} timings and {sum(map(len, samples.values()))} retained samples")
