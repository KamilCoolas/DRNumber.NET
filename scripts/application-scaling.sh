#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."
project=samples/Applications
mkdir -p .artifacts
out=$(mktemp -d "$PWD/.artifacts/application-scaling.XXXXXX")
echo "Scaling evidence: $out"
dotnet build "$project" -c Release
/usr/bin/time -v -o "$out/process-memory.txt" dotnet "$project/bin/Release/net10.0/Applications.dll" DataProcessing --scale > "$out/scaling.log"
python3 - "$out" <<'PY'
import csv
from pathlib import Path
import re
import sys

out = Path(sys.argv[1])
pattern = re.compile(r"n=(\d+) DR64 payload=(\d+) allocated array=(\d+); DR128 payload=(\d+) allocated array=(\d+)")
metrics = re.compile(r"^(.+?)\s+value=.* ns/task=([\d.]+) managed_B/task=([\d.]+)$")
with (out / "scaling.csv").open("w", newline="") as stream:
    writer = csv.writer(stream, lineterminator="\n")
    writer.writerow(("elements", "method", "mean_ns_per_task", "managed_bytes_per_task", "elements_per_second",
                     "DR64_payload_bytes", "DR64_array_allocation_bytes", "DR128_payload_bytes", "DR128_array_allocation_bytes"))
    shape = None
    for line in (out / "scaling.log").read_text().splitlines():
        if match := pattern.fullmatch(line):
            shape = list(map(int, match.groups()))
        elif shape and (match := metrics.fullmatch(line)):
            method, duration, allocated = match.groups()
            count, *memory = shape
            writer.writerow((count, method, duration, allocated, f"{1e9 * count / float(duration):.3f}", *memory))
PY
