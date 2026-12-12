#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."
project=benchmarks/DRNumber.Benchmarks
mkdir -p .artifacts
out=$(mktemp -d "$PWD/.artifacts/retained-operands.XXXXXX")
echo "Retained operand evidence: $out"
dotnet build "$project" -c Release
dotnet --info > "$out/environment.txt"
dll="$project/bin/Release/net10.0/DRNumber.Benchmarks.dll"
export DOTNET_GCHeapHardLimit=20000000
echo 'method,shape,count,element_payload_bytes,array_allocation_bytes,construction_allocation_bytes,retained_delta_bytes,process_repetition' > "$out/retained-operands.csv"
for method in DR64 DR128 Rationals ERational BigInteger; do
    for shape in shared heterogeneous; do
        for count in 1024 100000 1000000; do
            for repetition in 1 2 3; do
                result=$(dotnet "$dll" --retained-operands "$method" "$shape" "$count")
                echo "$result,$repetition"
            done
        done
    done
done >> "$out/retained-operands.csv"
