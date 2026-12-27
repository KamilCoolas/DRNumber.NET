#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
base=ebd8dbf8718da282450f14adfe74437face9ac80
if [[ ! -f ../../src/DRNumber/DRNumber.csproj ]]; then
    echo "Place benchmarks/CompetitiveSuite inside the DRNumber.NET checkout at $base." >&2
    exit 2
fi
root="$(cd ../.. && pwd)"
out="$root/.artifacts/competitive-pilot/$(date -u +%Y%m%dT%H%M%SZ)-$$"
mkdir -p "$out"
echo "Evidence: $out"
git -C "$root" rev-parse HEAD > "$out/revision.txt"
git -C "$root" status --porcelain -- src/DRNumber Directory.Build.props global.json > "$out/production-status.txt"
if ! git -C "$root" diff --quiet "$base" -- src/DRNumber Directory.Build.props global.json || [[ -s "$out/production-status.txt" ]]; then
    echo "Warning: changed baseline. Keep these results separate." >&2
fi
dotnet --info > "$out/dotnet.txt"
dotnet build CompetitiveSuite.csproj -c Release
exe=bin/Release/net10.0/CompetitiveSuite.dll
python3 census.py --fixtures "${PAIRS_PER_SPLIT:-20}" > "$out/fixtures.csv"
dotnet "$exe" verify < "$out/fixtures.csv" > "$out/observed.csv"
python3 compare.py "$out/fixtures.csv" "$out/observed.csv" > "$out/accuracy.csv"
case "${1:-smoke}" in
    verify) exit 0 ;;
    smoke) opts=(--filter '*Operators.DR64Best*' --job Dry --inProcess) ;;
    scalar) python3 v2/scalar.py "$exe" "${SCALAR_OUT:-$out/scalar}"; exit 0 ;;
    *) echo 'usage: bash run.sh [verify|smoke|scalar]' >&2; exit 2 ;;
esac
dotnet "$exe" "${opts[@]}" --artifacts "$out/bdn" 2>&1 | tee "$out/log.txt"
python3 - "$out" "${1:-smoke}" <<'PY'
import csv,sys,pathlib
files=list(pathlib.Path(sys.argv[1]).glob('bdn/results/*-report.csv'))
if len(files)!=1: raise RuntimeError('Expected exactly one BenchmarkDotNet report')
with files[0].open(encoding='utf-8-sig') as f:
    header=f.readline()
    f.seek(0)
    rows=list(csv.DictReader(f,delimiter=';' if header.count(';')>header.count(',') else ','))
if len(rows)!=(40 if sys.argv[2]=='smoke' else 320) or any(r.get('Mean','').strip() in ('','NA','-','?') for r in rows):
    raise RuntimeError('Incomplete timing report; inspect log.txt')
PY
