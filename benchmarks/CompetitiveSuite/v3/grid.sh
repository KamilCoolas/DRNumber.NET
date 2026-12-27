#!/usr/bin/env bash
# W is a dedicated scratch directory. V is the absolute v3 directory.
set -euo pipefail
mkdir -p "$W/grid"
git archive ea6fbd4 src Directory.Build.props global.json |tar -x -C "$W/grid"
sed -i 's/Exponent = e + (int)UInt128.TrailingZeroCount(n);/Exponent = Math.Min(0, e + (int)UInt128.TrailingZeroCount(n));/' "$W/grid/src/DRNumber/ExactBatch.cs"
for build in original trial; do
    root=$PWD
    if [[ $build == trial ]]; then root=$W/grid; fi
    dotnet build "$V/lab/Lab.csproj" -m:1 -c Release -p:ProductRoot="$root" --artifacts-path "$W/grid-$build"
done
for run in 1 2 3; do
    order="original trial"
    if [[ $run == 2 ]]; then order="trial original"; fi
    for build in $order; do
        DOTNET_TieredCompilation=0 taskset -c 5 dotnet "$W/grid-$build/bin/Lab/release/Lab.dll" grid >"$V/data/grid-$build-$run.csv" 2>"$W/grid-$build-$run.txt"
    done
    cmp "$W/grid-original-$run.txt" "$W/grid-trial-$run.txt"
done
