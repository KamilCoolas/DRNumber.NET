#!/usr/bin/env bash
# Export the committed harness with either production version into a new directory.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
case "$1" in
    b3) ref=ebd8dbf8718da282450f14adfe74437face9ac80 ;;
    b4) ref=HEAD ;;
    *) exit 2 ;;
esac
mkdir "$2"
git archive HEAD -- . ':!src' | tar -xf - -C "$2"
git archive "$ref" src | tar -xf - -C "$2"
