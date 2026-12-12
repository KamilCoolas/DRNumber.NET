#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."
if [[ ${OS:-} == Windows_NT ]]; then
    exec python scripts/check.py "$@"
fi
exec python3 scripts/check.py "$@"
