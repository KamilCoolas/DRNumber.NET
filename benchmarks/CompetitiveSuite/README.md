# DRNumber.NET competitive suite

[Choosing a numeric type](../../docs/choosing-a-number/README.md) · [Practical applications](../../docs/use-cases/README.md) · [Performance, accuracy and memory](../../docs/benchmarks/beta4/README.md)

[Phase one](v2/README.md) · [Phase two](v3/README.md) · [Division protocol](beta4-review/README.md) · [Public replay and provenance](PUBLIC.md)

## Original pilot 01

The pilot uses [the beta.3 source revision](https://github.com/KamilCoolas/DRNumber.NET/commit/ebd8dbf8718da282450f14adfe74437face9ac80). This directory is additive. It does not change library sources, the solution, packaging or workflows. The Polish offline report is DRNumber-benchmark.html.

## Scope and reproducibility

* Run `bash replay.sh` here on Linux with CPython 3.12, standard library and sha256sum. The scripts use assertions, so do not enable Python optimization. Use JOBS to adjust census concurrency. The error simulation uses five workers. The scripts regenerate the reports in this folder. SHA checks assume the same interpreter, floating-point implementation and line endings. Optional UI checks use `node check-dashboard.cjs` (simulated DOM) or `python3 browser_test.py` (Playwright and installed Chromium).
* PLAN.md and census.py were hashed before the first full census. This is a local record, not an externally timestamped preregistration. Row generation and fit criteria were unchanged. The supplementary error model, workload comparisons and boundary observation below are exploratory. The verification split has now been examined. Collect fresh inputs before drawing confirmatory conclusions.
* beta3-source.csv is the [existing raw timing file](https://github.com/KamilCoolas/DRNumber.NET/blob/ebd8dbf8718da282450f14adfe74437face9ac80/docs/benchmarks/beta3/final/isolated-timing.csv) copied for offline use. The original source and benchmark records are distributed under the enclosed project MIT license. beta3-replay.csv recomputes median, MAD, nearest-rank P95 and median managed allocation over the 20 timing intervals in each of 362 cells. P95 refers to interval averages. No new .NET timing run has been made in this environment. See the [original methods](https://github.com/KamilCoolas/DRNumber.NET/blob/ebd8dbf8718da282450f14adfe74437face9ac80/docs/benchmarks/beta3/final/README.md) for phase boundaries and limitations. The application panel exports full GMP output. The older competitive panel returns low words. Do not pool the panels or treat managed allocations as native costs.
* The .NET project and run.sh are uncompiled candidates pending the pinned SDK and package restore. Run them in a complete checkout. The embedded Python checks require no checkout. Do not publish performance claims from dry runs.

## Census design

1,000,000 nonzero pairs, random signs, sampling with replacement within each stratum. Count the left operand once for input statistics. For each of four operations form the exact target using both source ratios. No auxiliary zeros. No pooling into a headline score. Seeds are stable per family and split. Each family has 80% development and 20% verification. Sampling bounds are inclusive. Large exact numerators and denominators are reduced before fitting.

| Stratum | Draw | Pairs |
|---|---|---:|
| small_int | magnitude 1 to 10^6 | 50,000 |
| large_int | 2^53 to 2^96−1 | 50,000 |
| decimal | coefficient 1 to 10^9, scale 1 to 6 | 100,000 |
| precision_decimal | coefficient 10^18 to 2^96−1, scale 10 to 28 | 100,000 |
| small_ratio | numerator 1 to 10,000, denominator 2 to 10,000 | 100,000 |
| large_ratio | shared width parameter 25 to 75 per draw, components below 2^width | 100,000 |
| scaled_ratio | numerator 1 to 1000, denominator 2 to 1000, binary scale −600 to 600 | 100,000 |
| binary64 | uniform normal exponent code and fraction field | 100,000 |
| binary113 | uniform 113-bit significand, normal exponent −900 to 900 | 100,000 |
| wide | coefficient 1 to 65535, exponent −18,000 to 18,000 | 100,000 |
| boundary | 1/4, 1/2 or 3/4 ULP above a binary point at 24, 52, 53, 112 or 113 bits | 50,000 |
| mixed | independent uniform family selection among the preceding eleven for each operand | 50,000 |

coverage.csv retains both splits. summary.csv combines them by count. For operations, target_fits is the number of mathematical answers that fit, operands_fit counts pairs where both inputs fit, all_fit counts the intersection. For input rows all three fields coincide. All percentages use the full stratum size. The results describe synthetic distributions. Exact input fit by itself implies no guarantee for a series of operations.

For reduced absolute magnitudes write x = a/b × 2^k with odd a,b. At rational field width m and scale j we require bitlen(a)+max(k−j,0) ≤ m and bitlen(b)+max(j−k,0) ≤ m. Test the resulting integer interval against the signed exponent limits. Also accept dyadics representable by the binary component. System.Decimal needs a coefficient below 2^96 at some decimal scale 0–28. IEEE rows refer to mathematical formats. validate.py independently enumerates scales and checks reduced Fraction targets on a subset. See [format specification](https://github.com/KamilCoolas/DRNumber.NET/blob/ebd8dbf8718da282450f14adfe74437face9ac80/docs/FORMAT.md).

## A guaranteed exact domain

For two rational sources with absolute numerators and positive denominators at most M, the absolute numerator of addition or subtraction is at most 2M². All other components of the four operations are bounded by M² before reduction, except division by zero which is excluded. Thus scale zero suffices when 2M² ≤ 2^m−1. For m = 28 and 58 this gives M = 11,585 and 379,625,062 respectively. These uniform integer bounds are sharp. At M+1 choose (M+1)/M and M/(M+1). Their sum has numerator 2M²+2M+1 and denominator M(M+1). They are coprime. The odd numerator exceeds the field limit in each case, so moving powers of two cannot help. In both cases the denominator has an odd factor above one, ruling out binary mode. selftest.py checks both counterexamples. This result is for one operation, with exact inputs.

## Error simulation

errors.csv uses the 200,000 verification pairs, five targets each. Rounded inputs and one rounded operation are modeled for IEEE binary64, binary128, DR64 Binary and DR128 Binary. Each DR Binary encode first checks both representations for an exact match. All remaining cases use nearest-even binary rounding with subnormal and overflow handling. These are mathematical predictions. No BestFraction claim follows. check_errors.py cross-checks the IEEE double path on 250 pairs per stratum against Python binary64 conversions and hardware arithmetic. It also checks exact counts against the census.

The score is abs(observed−exact)/max(1,abs(exact)). Count tolerances with integer arithmetic. Each threshold uses all trials including failures. Input overflow, operation overflow and a divisor rounded to zero are separate exclusive failures. nonzero_to_zero overlaps finite inexact observations. Log2 quantiles refer to finite inexact results only, nearest rank, with blank cells for empty subsets. Near zero, normalized tolerance alone can hide large relative errors. These measurements do not measure error propagation in long reductions.

## New .NET runs on a benchmark host

Unpack the ZIP at the root of a clean DRNumber.NET checkout. Only benchmarks/CompetitiveSuite is added. Ensure the SDK pinned by global.json (10.0.405), Bash, Git, Python 3.12 and NuGet restore are available. No production package dependency is added. From the repository root run

```bash
bash benchmarks/CompetitiveSuite/run.sh verify
bash benchmarks/CompetitiveSuite/run.sh smoke
bash benchmarks/CompetitiveSuite/run.sh scalar
```

verify streams 20 pairs per split per stratum to both widths and both policies (480 pairs, 9,600 result rows). Increase PAIRS_PER_SPLIT gradually. It checks TryFromFractionExact against the census on each left operand, compares decoded Binary results and statuses to the independent Python model, and checks guaranteed exact cases under both policies. BestFraction on other inputs is measured against the exact source answer, without asserting optimal rounding. selftest.py checks the parser on synthetic rows, including a deliberate corruption. Output goes to .artifacts/competitive-pilot in timestamped folders. Run the existing full project audit separately. Smoke uses Dry and is a build/execution check only.

Scalar is an independent throughput benchmark with 320 cells, three launches, five warmup iterations and twelve measurement iterations per launch. Each invocation writes 256 independently computed results into a preallocated array. The operator path uses preconverted inputs. All generated integer ratios here fit both DR formats exactly. Double and Decimal can round on input. Create measures construction from two Int32 components. Rationals and ERational return their ordinary API output without an extra canonical export. This is an operator cost comparison, not a ranking for identical output contracts. No latency or end-to-end parsing claims. Scale profiles in the Python census differ from these operator fixtures. Inspect emitted reports, disassembly if needed, and run noise before drawing conclusions. Repeat on a second physical host.

## Next experiments

Collect the new scalar measurements and per-policy observations before changing production. Investigate final encoding for changing denominators separately from exact state updates. Compare repeated and mixed denominators on independent data, check ERational normalization, then extend to dot products, timestamps, unit conversions, long sequences and memory scaling. The pilot has no real application population, second host, measured latency, new native baselines or full BestFraction oracle.
