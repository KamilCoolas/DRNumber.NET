# Phase 1 replay

The supplied pilot is archived at local commit `0770d08`. Its frozen inputs, Python scripts, six outputs and Polish dashboard remain unchanged. The English dashboard is `../DRNumber-benchmark.en.html`. This directory contains new evidence and checks. All builds target the product tree at `ebd8dbf8718da282450f14adfe74437face9ac80`, including local benchmark-only commits.

## Reading existing evidence

From `benchmarks/CompetitiveSuite`, with Python 3.11+ and assertions enabled, run

```bash
sha256sum -c frozen.sha256
sha256sum -c results.sha256
python3 v2/report.py
python3 v2/dashboard.py
sha256sum -c v2/manifest.sha256
```

`report.py` reads the compressed raw BDN JSON, diagnostics and measured accuracy. It verifies all 576 accuracy cells against format coverage where applicable and reconciles every verification Binary cell with the frozen error counts, overflow classes, loss to zero and threshold 10⁻¹². It checks all launch and sample counts. The HTML embeds the data and needs no server.

## New measurements

Use Linux x64, SDK 10.0.405 on PATH, GCC, GMP development headers, quadmath, MPFR development headers and libmpfr.so.6. Python 3.13.11 was used here. When headers live outside the standard include directories, set C_INCLUDE_PATH. No dependency is added to the library. Adjust CPU affinity if necessary. Run from repository root in a fresh benchmark checkout or retain the existing evidence first.

```bash
set -euo pipefail
export DOTNET_TieredCompilation=0
work="$PWD/.artifacts/phase1-replay"
mkdir -p "$work"
bash benchmarks/CompetitiveSuite/replay.sh
bash benchmarks/CompetitiveSuite/run.sh verify
bash benchmarks/CompetitiveSuite/run.sh smoke
export SCALAR_OUT="$work/final"
taskset -c 3 bash benchmarks/CompetitiveSuite/run.sh scalar
cd benchmarks/CompetitiveSuite
exe=bin/Release/net10.0/CompetitiveSuite.dll
for n in 10 200 80000; do
    /usr/bin/time -v python3 v2/audit.py "$exe" "$work/audit$n" --limit "$n" --jobs 8 --stride 250
done
taskset -c 3 bash v2/panels.sh "$work/panels"
dotnet build -c Release -p:DefineConstants=DRNUMBER_RESEARCH_TRACE --artifacts-path "$work/trace"
LD_LIBRARY_PATH="$work/panels" dotnet "$work/trace/bin/CompetitiveSuite/release/CompetitiveSuite.dll" trace 2>"$work/trace.txt"
dotnet build ../DRNumber.Benchmarks -c Release --artifacts-path "$work/control"
python3 v2/control.py "$work/control/bin/DRNumber.Benchmarks/release/DRNumber.Benchmarks.dll" "$work/panels" "$work"
```

The quick verify mode retains a small CSV for compatibility. Use `v2/audit.py` for larger samples. Its default cap of 80,000 per split covers the full design. The 24 family/split checkpoints use atomic renames, deterministic zero-based indices and a version manifest. Repeat the command with the same binaries and output folder to resume. The first million-pair audit used a separate Release build at revision `933450a` with six workers on CPUs 0–2, 4–10 and 12–15. The final audit used the final scalar binaries, eight workers and the full CPU set. A rebuilt executable with a new hash needs a fresh directory. Set `--stride 1` for the slow oracle on every finite BestFraction observation. The final recorded stride was 250. The earlier series used 1,000. For a case at index i, use `next(itertools.islice(census.pairs(family, split, i+1), i, None))` in Python.

Each checkpoint contains the first two raw samples, every disagreement and counters. For each of widths 64 then 128 the row contains two exact-or-fail words (dash for failure), then Binary and BestFraction groups of left, right, add, subtract, multiply and divide. Words are hexadecimal. Slash suffixes are independent oracle words. I denotes input overflow, O result overflow, Z zero divisor. The Python decoder validates canonical zero, decodes payloads and reduces fractions. BestFraction is checked against the exact source, exact cases on the stored operands, statuses and the oracle subset. On every finite inexact case its error must be no larger than the Binary error on the very same stored inputs. If that error interval excludes the full positive rational range in magnitude, the binary candidate must win. Inexact oracle cases require the actual word, exact cases allow numerically equivalent words. The pilot `compare.py` alone cannot certify inexact BestFraction results. The frozen generator excludes zero, so directed zero-divisor tests bypass its division helper.

For a new report in a separate copy of the suite, replace `v2/evidence/audit` with the new audit80000 folder, copy control*.csv, trace.txt and host metadata into v2/evidence, run `python3 v2/report.py "$work"`, then `python3 v2/dashboard.py`. The output checksums will differ. Browser verification needs Node.js, Playwright 1.58.2 and its Chromium and Firefox binaries. Set NODE_PATH to the directory containing the playwright package and PLAYWRIGHT_BROWSERS_PATH if needed. Run `node v2/browser.cjs`. Tests use real offline headless engines and isolated profiles.

## Timing contracts

* The original generated BDN build failed with no diagnostic error count. The in-process emit toolchain passed Dry. Dry measures no production claim. A first filter also selected the Decimal method outside its shape, yielding 75 rows. The runner now anchors on Shape and rejects incomplete cells. The first complete series, including overlap with audit and investigations, is preserved at `bb9b4be`. The final scalar series ran separately from other numerical panels. No production changes separate the trials.
* Each scalar run starts a new process per shape, 40 cases per process, three processes per shape. Each cell has five warmups and twelve measured iterations targeting 12 ms for this exploratory run, down from the proposed 150 ms. One invocation writes 256 outputs. The generator and timed loop are unchanged. JIT tiering, forced GC between iterations, overhead subtraction and outlier removal are disabled. OS noise, collection and loop costs remain. Resume via the same SCALAR_OUT. MemoryDiagnoser values are rounded and can include host overhead. The independent current-thread check reports bytes over eight warmed invocations. The dashboard uses that check for scalar allocations. No native byte costs are inferred from managed bytes.
* `check.csv` covers the actual 256 outputs of each scalar cell. Rationals and ERational return raw API results. Oracle checks cover inexact DR results on these fixtures. Exact counts for double and decimal compare decoded outputs against the original ratios. `scalar.csv` joins these to process timings. The baseline numerical contract differs for some rows. The operation includes a store, an amortized dispatch and array access. There is no dependency between consecutive outputs.
* The other panels use a typed delegate per task with calibration to at least 2 ms unless the iteration cap is reached, four warmups and twelve observations in each of three launches. Raw CSV columns are scenario, method, interval, invocations, operations per invocation, total ns and managed bytes. The timing loop keeps the return alive outside measurement. `phases-*.txt` includes the existing application correctness and native memory audit, followed by diagnostics. The two native memory rows per scenario give retained, warm gross, warm peak, full gross and full peak bytes. The phase probes overlap. They cannot be added to reproduce an end-to-end time.
* DR64.neighbors calls the actual bounded-neighbor helper via a prebound delegate at the same exponents. It excludes scoring and packing. Forced fallback calls the private reduced BigInteger overload directly, including on inputs that would normally exit early. The separate trace build records real paths. Covariance uses the reference on stored DR64 inputs. Moments probes measure an alternate decomposition. DR128.best on this row encodes that same DR64-derived ratio. The offset-statistics control uses each width's own stored values.
* The application ERational tests compare canonical output with reduction at the end, every element or every eight elements. The plain-add and accumulate probes omit final reduction. ERational.export converts through byte arrays and reduces with BigInteger. All controlled variants agree numerically.
* Grid vectors are exact dyadics p/256 and powers of two 1–8. The managed Generic Math loops, delegate-based PeterO and BigInteger loops and batched native calls use preallocated output arrays. MPFR has 113-bit precision and nearest-even rounding with its own exponent range. PeterO uses Binary128 and Decimal128 contexts. The native code checks every output against the exact dyadic reference. GMP's comparison via double is valid on this bounded grid. Chain workloads store and verify all 256 intermediate results, including the final return to the start. API probes include delegate dispatch. Identity is a control. Int128 inputs have a 66-bit shift. Formatting uses general text, JSON uses the library converters and binary writes use reusable buffers.
* `control.py` uses the project's original isolated runner with one process per case on CPU 6, 256 MiB managed heap setting and 20 intervals per launch. The suffix tier 1 means tiered compilation enabled, tier 0 disabled. These are configuration flags. There is no guarantee of a specific JIT tier during any interval.
* All summary CSVs use the interval averages for the median, mean, sample SD and MAD. The approximate 95% interval uses the mean of three launch means ± 4.30265 times their sample SD divided by √3. A wide interval signals uncertainty. rate_s is 10⁹ divided by median ns. Only the historical table has P95, for interval averages. No percentile describes individual-operation latency.
