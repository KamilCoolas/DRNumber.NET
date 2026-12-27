#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
dest=${1:?output directory}
mkdir -p "$dest"
dest=$(cd "$dest" && pwd)
export DOTNET_TieredCompilation=0
dotnet build CompetitiveSuite.csproj -c Release
exe=bin/Release/net10.0/CompetitiveSuite.dll
gcc -O3 -fPIC -shared ../DRNumber.Benchmarks/native/competitive.c -o "$dest/libdrn_competitive.so" -lgmp -lquadmath
gcc -O3 -Wall -fPIC -shared v2/vectors.c -o "$dest/libvectors.so" -lgmp -l:libmpfr.so.6 -lquadmath
export LD_LIBRARY_PATH="$dest:${LD_LIBRARY_PATH:-}"
dotnet "$exe" check-scalar > "$dest/check.csv"
python3 v2/edges.py "$exe" > "$dest/edges.txt"
for suite in extended phases; do
    for run in 1 2 3; do
        echo "$suite $run"
        file="$dest/$suite-$run"
        dotnet "$exe" "$suite" > "$file.tmp" 2> "$file.txt"
        mv "$file.tmp" "$file.csv"
    done
done
