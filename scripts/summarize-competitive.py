#!/usr/bin/env python3
"""Join numerical eligibility, latency and projected operand storage."""

import csv
from pathlib import Path
import sys

root = Path(sys.argv[1])
methods = {
    "Double": "double", "Neumaier": "neumaier", "Decimal": "decimal", "Dr64": "DR64",
    "Dr128": "DR128", "Rational": "BigInteger-rational", "Gmp": "GMP", "Quad": "binary128",
}
accuracy = {(r["task"], r["method"]): r for r in csv.DictReader((root / "competitive-accuracy.csv").open())}
times = {}
for phase, suffix in (("prepared", "Prepared"), ("complete", "Full")):
    with (root / f"competitive-{phase}.csv").open() as stream:
        for row in csv.DictReader(stream):
            method = methods[row["method"].removesuffix(suffix)]
            task = row["Scenario"]
            if accuracy[(task, method)]["status"] == "finite":
                times[(task, method, phase)] = float(row["median_ns"])

writer = csv.writer(sys.stdout, lineterminator="\n")
writer.writerow(("task", "method", "complete_ns", "prepared_ns", "normalized_error", "normalized_error_log2", "operand_payload_bytes",
    "tolerance_eligible", "exact", "accuracy_latency_nondominated", "payload_latency_nondominated_among_eligible"))
for task, method in sorted(accuracy):
    row = accuracy[(task, method)]
    if row["status"] != "finite":
        continue
    error = float(row["normalized_error_log2"])
    time = times[(task, method, "complete")]
    payload = row["retained_operand_payload_bytes"]
    eligible = row["relative_tolerance_1e_12"] == "True"
    peers = [(m, r) for (t, m), r in accuracy.items() if t == task and r["status"] == "finite"]
    accurate_frontier = not any(
        float(r["normalized_error_log2"]) <= error and times[(task, m, "complete")] <= time and
        (float(r["normalized_error_log2"]) < error or times[(task, m, "complete")] < time)
        for m, r in peers
    )
    storage_frontier = ""
    if eligible and payload:
        storage_frontier = not any(
            int(r["retained_operand_payload_bytes"]) <= int(payload) and times[(task, m, "complete")] <= time and
            (int(r["retained_operand_payload_bytes"]) < int(payload) or times[(task, m, "complete")] < time)
            for m, r in peers if r["relative_tolerance_1e_12"] == "True" and r["retained_operand_payload_bytes"]
        )

    writer.writerow((task, method, time, times[(task, method, "prepared")], row["normalized_error"], row["normalized_error_log2"], payload,
        eligible, row["exact_result"], accurate_frontier, storage_frontier))
