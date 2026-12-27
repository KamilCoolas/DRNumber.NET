#!/usr/bin/env bash
set -euo pipefail
dotnet build tests/DRNumber.Tests -m:1 -c Release
exe=tests/DRNumber.Tests/bin/Release/net10.0/DRNumber.Tests.dll
for flavor in '' --baseline; do
  dotnet "$exe" --smoke $flavor
  dotnet "$exe" --certified-ties $flavor
  dotnet "$exe" --window-only $flavor
  dotnet "$exe" --fuzz 214365 2000 $flavor
done
