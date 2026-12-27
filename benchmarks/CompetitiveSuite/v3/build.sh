#!/usr/bin/env bash
set -euo pipefail
V=$(cd "$(dirname "$0")" && pwd)
root=$(realpath "$1")
out=$(realpath -m "$2")
dotnet build "$V/Phase2.csproj" -m:1 -c Release -p:ProductRoot="$root" --artifacts-path "$out"
if [[ ${3:-} == aot ]]; then
    dotnet publish "$V/Phase2.csproj" -m:1 -c Release -p:ProductRoot="$root" --artifacts-path "$out/native" -p:PublishAot=true -r linux-x64 -o "$out/aot"
fi
