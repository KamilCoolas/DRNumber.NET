#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."
mkdir -p .artifacts
out=$(mktemp -d "$PWD/.artifacts/competitive.XXXXXX")
echo "Benchmark evidence: $out"
project=benchmarks/DRNumber.Benchmarks
gcc -O3 -Wall -Wextra -Werror -fPIC -shared "$project/native/competitive.c" -o "$out/libdrn_competitive.so" -lgmp -lquadmath
export LD_LIBRARY_PATH="$out${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
dotnet build "$project" -c Release
dll="$project/bin/Release/net10.0/DRNumber.Benchmarks.dll"
if [[ ${1:-} == --applications || ${1:-} == --applications-audit ]]; then
    dotnet "$dll" --application-audit > "$out/accuracy.csv"
    dotnet "$dll" --application-memory > "$out/memory.csv"
    {
        dotnet --info
        gcc --version
        pkg-config --modversion gmp
        lscpu
        cat /etc/os-release
        taskset -pc "$$"
    } > "$out/environment.txt"
    if [[ $1 == --applications-audit ]]; then exit 0; fi
    dotnet "$dll" --job short --launchCount 2 --warmupCount 3 --iterationCount 5 --iterationTime 100 \
        --filter '*ApplicationPanel*' --artifacts "$out/bdn" | tee "$out/run.log"
    python3 scripts/competitive-timings.py "$out" --applications
    python3 scripts/check-applications.py --evidence "$out" --write
    exit 0
fi
dotnet "$dll" --competitive-audit > "$out/competitive-accuracy.csv"
dotnet "$dll" --competitive-memory > "$out/native-memory.csv"
{
    dotnet --info
    gcc --version
    pkg-config --modversion gmp
    lscpu
    cat /etc/os-release
} > "$out/environment.txt"
if [[ ${1:-} == --audit-only ]]; then exit 0; fi
dotnet "$dll" --job short --launchCount 1 --warmupCount 3 --iterationCount 5 --iterationTime 40 \
    --filter '*WidthCompetitivePanel*' --artifacts "$out/bdn" | tee "$out/run.log"
python3 scripts/competitive-timings.py "$out"
python3 scripts/summarize-competitive.py "$out" > "$out/competitive-projections.csv"
