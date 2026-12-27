#!/usr/bin/env bash
# Run in a clean phase-one source snapshot or candidate tree.
set -euo pipefail
export BuildInParallel=false
cd "$1/benchmarks/CompetitiveSuite"
dotnet build CompetitiveSuite.csproj -c Release -m:1
export DOTNET_CLI_TELEMETRY_OPTOUT=1
opts=(--filter '*Operators*' --iterationTime 12 --iterationCount 5 --warmupCount 4 --launchCount 1)
if [[ ${3:-} == long ]]; then
    opts=(--filter '*Operators.DR64Best*Small*Add*' '*Operators.DR128Best*Large*Divide*' --iterationTime 120 --iterationCount 5 --warmupCount 4 --launchCount 3)
fi
taskset -c "${CPU:-3}" dotnet bin/Release/net10.0/CompetitiveSuite.dll "${opts[@]}" --unrollFactor 1 --noOverheadEvaluation --outliers DontRemove --exporters json --artifacts "$2"
