# Public benchmark provenance

The original phase reports, gate definitions and observations retain the local experiment identifiers. Those identifiers describe the chronology of the work. Use these public sources for replay.

| Experiment | Public source |
| --- | --- |
| beta.3, pilot and phase one | Product at `ebd8dbf8718da282450f14adfe74437face9ac80` and the checked-in phase-one harness. The combined snapshot is `7a20a72`. |
| Two-grid rounding trial | `452ff9f`, with the [prototype patch](v3/stein.patch) for the separate odd-GCD trial |
| beta.4 product at phase two | `7fd3a7f`, also the production tree of this release |
| Phase-two tables, dashboard and checksums as recorded | `2ef2563` |

The original branch remains local. The public history starts at beta.3. Eleven logs under `v2/evidence` replace local checkout and SDK paths with `$PUBLIC_REPO` and `$DOTNET_ROOT`. They are `dr-audit10`, `dr-audit200`, `dr-audit80000`, `failed-smoke.txt`, `final-audit.txt`, `host.txt`, `rejected-filter.txt`, `resume.txt`, `scalar-run.txt`, `smoke.txt` and `verify.txt`. Trailing whitespace was removed from two logs and a final blank line from the pilot license. The v2 manifest accounts for the log edits. The v3 manifest accounts for the public replay scripts and instructions. No measurement CSV, compressed BDN report or dashboard changed.

## Verify from a clean beta.4 checkout

Use a normal clone with the beta.3 commit available. The following commands build the same operator harness with each product tree. The exported directories are for benchmarking. Use the actual release checkout to pack.

```bash
set -euo pipefail
export BuildInParallel=false
suite=benchmarks/CompetitiveSuite
out=$(mktemp -d)
for version in b3 b4; do
  bash "$suite/v3/export.sh" "$version" "$out/$version"
  (
    cd "$out/$version/$suite"
    dotnet build -c Release -m:1
    dotnet bin/Release/net10.0/CompetitiveSuite.dll check-scalar > "$out/$version.csv"
  )
done
cmp "$out/b3.csv" "$out/b4.csv"
(
  cd "$suite"
  for file in frozen.sha256 results.sha256 v2/manifest.sha256; do sha256sum -c "$file"; done
  cd v3
  sha256sum -c manifest.sha256
  python3 verify.py
)
```

Run generators only in disposable copies. Use the [phase-one notes](v2/README.md), [phase-two collection procedure](v3/README.md) and [release review](beta4-review/README.md) for separate contracts. Keep package checksums from phase two distinct from the final release checksums.
