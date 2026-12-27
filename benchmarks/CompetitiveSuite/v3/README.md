# Phase 2 · reproduction and evidence

[Offline English dashboard](index.html) · [Polish assessment](../RAPORT-FAZA-2.md) · [Frozen gates](GATES.md) · [Phase 1](../DRNumber-benchmark.en.html)

The public beta.3 baseline is ebd8dbf8718da282450f14adfe74437face9ac80. Check out the reviewed beta.4 revision before replay. The [public source map](../PUBLIC.md) explains the original local identifiers. The production library has no benchmark or external package references.

## Inspect without measuring

Run in a disposable copy of this directory and its parent tree (generators replace files), with Python 3.13 and assertions enabled. Nothing requires a web server.

```bash
sha256sum -c manifest.sha256
python3 verify.py
python3 tables.py
python3 dashboard.py
node browser.cjs
```

The optional last step needs Playwright and its Chromium and Firefox binaries. The HTML embeds the data. The comparison table, tolerance masks and stored release data remain readable without installing any SDK. The main entry point links back to the untouched phase-one dashboard. Column names ending in bytes or B denote managed bytes per task unless explicitly labeled native. Median, mean, MAD and SD describe interval averages. A rate is 1e9 divided by median ns. Neither the distribution of individual calls nor its tail can be recovered from those averages.

## Fresh collection

Use a **separate clean checkout** for remeasurement. Collectors write to data, and paired.py verifies hashes before reusing checkpoints. Use a fresh output directory for each new run. Keep archives outside any other solution tree with matching project names. Install the pinned .NET 10 SDK, Linux x64 Native AOT prerequisites, GCC with GMP headers and quadmath, taskset and Python. The recorded host used SDK 10.0.405, runtime 10.0.16, GCC 15.2, Ryzen 7 9800X3D, Linux x64 and the performance governor. The measurements used a local NuGet cache and offline equivalent packages. Restore the exact versions declared in the projects. Run at repository root.

```bash
set -euo pipefail
export S="$PWD/benchmarks/CompetitiveSuite" V="$PWD/benchmarks/CompetitiveSuite/v3"
export W=$(mktemp -d)
export BuildInParallel=false
unset DOTNET_TieredCompilation DOTNET_TieredPGO COMPlus_TieredCompilation COMPlus_TieredPGO
for v in 3 4; do
  bash "$V/export.sh" "b$v" "$W/src$v"
  bash "$V/build.sh" "$W/src$v" "$W/b$v" aot
done
gcc -O3 -fPIC -shared benchmarks/DRNumber.Benchmarks/native/competitive.c -o "$W/libdrn_competitive.so" -lgmp -lquadmath
export LD_LIBRARY_PATH="$W:${LD_LIBRARY_PATH:-}"
for v in 3 4; do
  CPU=4 bash "$V/bdn.sh" "$W/src$v" "$W/scalar$v"
  CPU=4,12 bash "$V/bdn.sh" "$W/src$v" "$W/two$v"
  CPU=3 bash "$V/bdn.sh" "$W/src$v" "$W/long$v" long
done
export exe3="$W/src3/benchmarks/CompetitiveSuite/bin/Release/net10.0/CompetitiveSuite.dll"
export exe4="$W/src4/benchmarks/CompetitiveSuite/bin/Release/net10.0/CompetitiveSuite.dll"
python3 "$V/replay.py" "$exe3" "$exe4"
python3 "$V/trace.py" "$W"
python3 "$V/mini.py"
for i in 1 2 3; do taskset -c 6 dotnet "$exe4" phases >"$V/data/phases$i.csv"; done
(cd "$W" && taskset -c 3 dotnet b3/bin/Phase2/release/Phase2.dll profile 3 5 >"$V/data/profile.csv")
cp "$W/fractions.tsv" "$V/data/"
(cd "$V" && python3 -c 'from profile import *; import os; w=Path(os.environ["W"]); [import_bdn(w/x,x) for x in ("scalar3","scalar4","long3","long4","two3","two4")]')
```

Use CPU sets available on your own machine and record their topology. CPUs 3 and 11, 4 and 12, 5 and 13 are pairs of logical siblings on this host. A singleton affinity makes .NET see only one processor. Preserve serial MSBuild for auto-generated references. A failed high-priority request leaves both versions at ordinary priority. Full BDN JSON, disassembly, EventPipe traces and build logs stay in the local work directory.

```bash
python3 "$V/paired.py" "$W/runtime" scalar "$W/b3" --configs 12345 --ms 3
python3 "$V/paired.py" "$W/runtime-key" key "$W/b3" --configs 12345 --ms 8
for job in "main key 120 3" "confirm key 135 3" "dual key 115 3,11" "basic basic 7 3" "controls basic 15 3" "control2 basic 27 5,13" "batch batch 4 3" "cleanBatch batch 5 3"; do
  set -- $job
  python3 "$V/paired.py" "$W/$1" "$2" "$W/b3" "$W/b4" --ms "$3" --cpu "$4"
done
python3 "$V/paired.py" "$W/native" key "$W/b3" "$W/b4" --configs 5 --ms 16
python3 "$V/paired.py" "$W/tieroff" basic "$W/b3" "$W/b4" --configs 4 --ms 8
for builder in steady choose_retests; do
  python3 "$V/$builder.py" "$W/$builder-src"
  cp Directory.Build.props "$W/$builder-src/"
  for v in 3 4; do
    dotnet build "$W/$builder-src/Phase2.csproj" -m:1 -c Release -p:ProductRoot="$W/src$v" --artifacts-path "$W/$builder-bin/b$v"
  done
  mode=key; ms=140; name=steady
  if [[ $builder == choose_retests ]]; then mode=basic; ms=110; name=retest; fi
  python3 "$V/paired.py" "$W/$name" "$mode" "$W/$builder-bin/b3" "$W/$builder-bin/b4" --cpu 5,13 --ms "$ms"
done
```

The last two scripts generate a timing variant adding at least 800 ms of warmup per cell and a fixed set of suspects from the archived basic and controls pairs. The latter includes two ordinary controls. For a new report copy the completed named measurement directories into the fresh checkout's v3/data before running tables.py. Do not mix checkpoints. The runtime control panel uses 6 shapes × 4 operators × 8 methods. The key panel measures ten full sums and two final encodes. The timing harness returns its actual last result and stops allocation accounting before KeepAlive. Positions alternate AB, BA, AB between launches. Each process runs the same case order. Five intervals per launch contribute to descriptive statistics. For the ratio take one median per launch, log the three matched speedups and exponentiate mean ± 4.302653 × sample SD / √3. These exploratory intervals assume independent pairs and approximately normal log ratios. They have two degrees of freedom and no multiple-comparison correction.

The window-only production tree is available in public history at 452ff9f. The odd-GCD prototype applies stein.patch to it. The reduce trial uses the final arithmetic before the project version change. Run paired.py in key mode for b3/window at 20 ms, window/stein at 16 ms, and batch mode for window/reduce at 3 ms. Sources used to produce post-trial binaries are separate archives. The one-off grid change is reproduced by grid.sh in its own scratch tree. Trial output is diagnostic. The product version bump and README entered before packaging, without altering the benchmark algorithms.

## Scale and accuracy

```bash
dotnet build "$V/lab/Lab.csproj" -m:1 -c Release --artifacts-path "$W/lab"
dotnet build "$V/lab/Lab.csproj" -m:1 -c Release --artifacts-path "$W/trace" -p:DefineConstants=DRNUMBER_RESEARCH_TRACE
lab="$W/lab/bin/Lab/release/Lab.dll"
python3 "$V/scale.py" "$lab" "$W/sizes"
DOTNET_TieredCompilation=0 taskset -c 5 dotnet "$lab" map >"$W/labmap.csv"
DOTNET_TieredCompilation=0 taskset -c 5 dotnet "$W/trace/bin/Lab/release/Lab.dll" map trace 2>"$W/tracing.txt"
for i in 1 2 3; do DOTNET_TieredCompilation=0 taskset -c 4 dotnet "$lab" stages "$V/data/fractions.tsv" >"$V/data/stages$i.csv"; done
bash "$V/grid.sh"
python3 "$V/accuracy.py" "$W"
(cd "$V" && python3 tables.py "$exe4" && python3 dashboard.py)
```

Scale uses one bounded child per size and type, 30 seconds, a 1 GiB managed heap limit, and sampled RSS cutoff 1,400,000 KiB. It stops a series on exhaustion. Independent larger fixed-format runs use at most ten million elements, sort through one million, and changing denominators through 4,096. Shared arbitrary and native operands stop at one million. The payload excludes array headers and referenced objects, except GMP includes its actual limb capacity. ERational payload is a lower bound. GC traffic, actual operand storage, state bit lengths and whole-process RSS are different measures. Native setup measures prepare and release. A query runs with prepared state and returns a complete result. Costs exclude random index creation and the reference calculation. Read probes XOR the raw words. Sort includes a copy. Covariance uses the same series on both sides. Integer ticks have an implicit scale of 1009, checked accumulation, and squared scale for products. The flexible exact types use common-denominator shortcuts or periodic reduction. The extended scale matrix for those types focuses on sums. Reuse models have an explicit evidence label. Values marked observed query time the repeated calls directly, adding the measured setup share arithmetically.

map.csv reports 304 source scenarios, both widths and both policies. The fields group varies significant source widths, exponent and gap. The blend group varies count, denominator pool and requested dyadic mix, subject to integer rounding. The boundary group includes subnormals. The stored count can differ from the requested mix. A policy applies to both load and final rounding. The normalized denominator is max(1, |source|). The tol column stores the strongest passing power of ten, 999 for exact and 0 for no listed threshold. Thresholds use integer comparisons before printing. policy.csv uses nearest-rank error quantiles across inputs. medianRatioNonzero excludes exact results. Traces count entries, including binary-only exits. Diagnostic probe times are non-additive. The independent small models enumerate complete rational grids and compare representable gaps including ties. widths.csv simulates arithmetic on ten source states for each field width. upper_bits=1024 covers 513–1024. The next bucket is unbounded.

For CPU diagnostics run dotnet-trace collect --profile dotnet-sampled-thread-time with the Phase2 batch 3 4 child and process the trace with report topN -n 40. Use DOTNET_TieredCompilation=0 with DOTNET_JitDisasm='DRNumber.*:EncodeReduced DRNumber.CertifiedWindow:* DRNumber.ExactAccumulator:AddTerm' on key 1 1. The separate BDN disassembly run uses the long filter pair with --disasm --disasmDepth 2, one launch and four iterations at 80 ms. The full audit, mutants, compatibility and packaging instructions are in [the release checklist](RELEASE.md).
