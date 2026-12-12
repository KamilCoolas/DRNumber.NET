#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."
out=$(mktemp -d)
version=$(dotnet msbuild src/DRNumber/DRNumber.csproj -getProperty:PackageVersion)
printf 'Reproduction artifacts: %s\n' "$out"
for build in first nested/second; do
    root="$out/$build"
    mkdir -p "$root/src"
    cp global.json Directory.Build.props LICENSE README.md CHANGELOG.md "$root/"
    mkdir "$root/src/DRNumber"
    cp src/DRNumber/*.cs src/DRNumber/DRNumber.csproj "$root/src/DRNumber/"
    (cd "$root"; dotnet pack src/DRNumber/DRNumber.csproj -c Release -o feed)
done
python3 - "$out" "$version" <<'PY'
from pathlib import Path
import hashlib
import sys
import zipfile

root = Path(sys.argv[1])
first = root / "first"
second = root / "nested/second"
failed = False

def compare(name, a, b):
    global failed
    same = a == b
    print(f"{name}: {'identical' if same else 'different'} {hashlib.sha256(a).hexdigest()}"
          + ("" if same else f" {hashlib.sha256(b).hexdigest()}"))
    failed |= not same

for extension in ("dll", "pdb"):
    path = f"src/DRNumber/bin/Release/net10.0/DRNumber.{extension}"
    compare(extension.upper(), (first / path).read_bytes(), (second / path).read_bytes())

for extension in ("nupkg", "snupkg"):
    path = f"feed/DRNumber.NET.{sys.argv[2]}.{extension}"
    with zipfile.ZipFile(first / path) as a, zipfile.ZipFile(second / path) as b:
        if set(a.namelist()) != set(b.namelist()):
            raise SystemExit(f"{extension}: member list differs")
        for name in sorted(a.namelist()):
            if a.read(name) != b.read(name):
                print(f"{extension}: differing member {name}")
    compare(extension, (first / path).read_bytes(), (second / path).read_bytes())

sys.exit(int(failed))
PY
