# Performance, accuracy and memory in beta.4

Use DRNumber64 (DR64) when small exact ratios fit and storage density matters. Try DRNumber128 (DR128) when larger fields preserve your inputs or reduce the work of rounding. For a known grid, benchmark scaled integers. For exact outputs beyond either word, benchmark a growing rational.

[Choose a type](../../choosing-a-number/README.md) · [Run the applications](../../use-cases/README.md) · [Division protocol](../../../benchmarks/CompetitiveSuite/beta4-review/README.md) · [Public replay](../../../benchmarks/CompetitiveSuite/PUBLIC.md)

## What improved over beta.3?

The new search proposes rational neighbors on two exponent grids and verifies the bracket with full integer residuals. Unsupported cases keep the previous fallback. Exact probes avoid approximation searches. Exact sums reduce large odd factors before widening.

Full changing-denominator tasks include loading exact inputs, summing and rounding once with BestFraction. **All four final results required rounding.** The 16-term and 64-term fixtures have different numerator patterns, so these rows do not measure scaling alone.

| Full sum | beta.3 µs | beta.4 µs | Paired speedup, approx. 95% interval | Managed B/task before → after |
| --- | ---: | ---: | --- | ---: |
| DR64, 16 | 26.993 | 2.597 | 10.36× [9.97, 10.77] | 56,216 → 2,960 |
| DR64, 64 | 47.215 | 11.965 | 3.91× [3.69, 4.14] | 103,712 → 5,032 |
| DR128, 16 | 4.132 | 3.403 | 1.21× [1.15, 1.28] | 5,016 → 3,864 |
| DR128, 64 | 16.123 | 13.190 | 1.23× [1.18, 1.28] | 11,448 → 6,152 |

DR128 missed the [1.3× goal](../../../benchmarks/CompetitiveSuite/v3/GATES.md) at both lengths. The [steady series](../../../benchmarks/CompetitiveSuite/v3/data/steady) used two SMT siblings, default JIT settings, at least 800 ms of additional warmup, then five intervals targeting 140 ms per process. We chose this series **after** observing JIT transitions in [dual](../../../benchmarks/CompetitiveSuite/v3/data/dual/pairs.csv). The [time medians](../../../benchmarks/CompetitiveSuite/v3/data/steady/metrics.csv) cover 15 interval means. [Speedups](../../../benchmarks/CompetitiveSuite/v3/data/steady/pairs.csv) use the geometric mean of three paired process-median ratios, beta.3 divided by beta.4, with Student intervals on log ratios. They need not equal the quotient of the displayed medians.

**Statistics.** Encoding the final DR64 covariance and variance alone improved 10.95× and 11.05×. The separate [cleanBatch Stats rows](../../../benchmarks/CompetitiveSuite/v3/data/cleanBatch/metrics.csv) measured the whole operations from arrays on one logical CPU. Covariance took 226.85 → 83.92 µs and variance 166.72 → 58.57 µs. DR64 had already rounded the shifted inputs. [Errors against source](../../../benchmarks/CompetitiveSuite/v3/data/key-errors.csv) were 7.79 × 10⁻¹⁰ and 1.03 × 10⁻⁹, both above 10⁻¹².

## How often did the operators preserve the exact result?

Exclude construction from the [phase-one accuracy checks](../../../benchmarks/CompetitiveSuite/v2/evidence/check.csv). Each method has eight operand profiles × four arithmetic operations × 256 input pairs. The release review reran [the same checks](../../../benchmarks/CompetitiveSuite/v2/ScalarCheck.cs) on both versions. All 320 rows including construction matched the archived CSV byte for byte.

| Method | Exact results / 8,192 | Within tolerance |
| --- | ---: | ---: |
| double | 1,704 | 8,192 |
| decimal | 2,446 | 8,192 |
| DR64, each policy | 7,123 | 8,192 |
| DR128, each policy | 8,192 | 8,192 |
| Rationals raw | 8,192 | 8,192 |
| ERational raw | 8,192 | 8,192 |

The tolerance is `abs(result − source target) / max(1, abs(source target)) ≤ 10⁻¹²`. Near zero that is an absolute bound. These counts describe the selected operands only. The raw rational operators can return unreduced fractions. Their [operator timings](../../../benchmarks/CompetitiveSuite/v3/data/operators2.csv) exclude canonical export.

## When do other methods win?

These diagnostic medians come **only** from the [phases panel](../../../benchmarks/CompetitiveSuite/v3/data/phases.csv), using complete tasks across three processes with 12 intervals each. Read each cell as **µs / managed bytes per task**. Native allocations are additional. See [the runner](../../../benchmarks/CompetitiveSuite/v2/Diagnostics.cs), [input definitions and export](../../../benchmarks/DRNumber.Benchmarks/ApplicationPanel.cs) and [native measurements](../../../benchmarks/CompetitiveSuite/v3/data/native.csv).

| Method | Repeated 64 | Mixed 64 | Changing 64 |
| --- | ---: | ---: | ---: |
| DR64 | 3.080 / 600 | 10.175 / 600 | 71.388 / 5,032 |
| DR128 | 2.119 / 1,112 | 13.848 / 1,112 | 77.700 / 6,152 |
| Rationals 2.3.0 | 14.855 / 9,760 | 10.584 / 7,128 | 16.500 / 16,896 |
| ERational 1.8.2 | 26.963 / 40,688 | 64,159.400 / 67,158,280 | 597.825 / 618,056 |
| GMP 6.3.0 | 6.381 / 0 | 6.354 / 0 | 7.673 / 264 |

The DR methods return one fixed-width number. Both widths produce the exact repeated and mixed totals. Both round the changing total. Rationals, ERational and GMP return complete fractions, including export for GMP. Rationals and GMP were faster on changing denominators while retaining the exact value. The large ERational mixed result includes normalization. [Separate stages](../../../benchmarks/CompetitiveSuite/v3/data/stages2.csv) show why this cost cannot stand for ordinary addition. These cross-library differences describe one panel. Only matched beta.3 and beta.4 measurements above estimate the effect of this update.

## Does half the storage mean half the cost?

For one million prepared values on a 1/1009 grid, DR64 occupied 8 MB, DR128 16 MB and Rationals 32 MB in array payload. With tiering off, DR64 BestFraction summed in **19.28 ms**, DR128 in **21.01 ms** and Rationals in **12.63 ms**. Each is a single measured iteration after a preliminary run. [Scale records](../../../benchmarks/CompetitiveSuite/v3/data/scale.csv) extend selected cases to ten million elements.

Array payload excludes headers and objects reached through references. Managed traffic during the query (64 B, 64 B and 0 B respectively) is distinct from [retained heap](../applications/retained-operands.csv) and [whole-process peak RSS](../../../benchmarks/CompetitiveSuite/v3/data/rss.csv). `RESOURCE_LIMIT` records an [experiment limit](../../../benchmarks/CompetitiveSuite/v3/scale.py). It gives no timing for the missing workload.

In the [304-scenario map](../../../benchmarks/CompetitiveSuite/v3/data/map.csv), compare `full`, `traffic` and `error` at equal ID under BestFraction. DR128 took less time, allocated fewer bytes and had smaller source error in **70** cases. At ID 1 it preserved all 16 inputs while DR64 preserved none. This grid offers examples to test against your own data, without a significance test at each point.

## Reproduce and inspect

The recorded machine ran Linux x64 on an AMD Ryzen 7 9800X3D, SDK 10.0.405, .NET 10.0.16 and BenchmarkDotNet 0.15.8. One shared host and a small number of launch pairs limit generalization. Thread affinity does not reserve a core. Intervals describe averages and cannot establish individual-call tail latency.

1. [Validate the public sources and manifests](../../../benchmarks/CompetitiveSuite/PUBLIC.md). Run generators in a disposable checkout. [Phase one](../../../benchmarks/CompetitiveSuite/v2/README.md) and [phase two](../../../benchmarks/CompetitiveSuite/v3/README.md) provide collection commands and raw intervals.
2. Open [phase one HTML](../../../benchmarks/CompetitiveSuite/DRNumber-benchmark.en.html) and [phase two HTML](../../../benchmarks/CompetitiveSuite/v3/index.html) locally from the checkout. Both contain their data and work offline.
3. Review the [original basic panel](../../../benchmarks/CompetitiveSuite/v3/data/basic/pairs.csv), [runtime controls](../../../benchmarks/CompetitiveSuite/v3/data/runtime/metrics.csv), [rejected grid change](../../../benchmarks/CompetitiveSuite/v3/grid.sh) and [differential replay](../../../benchmarks/CompetitiveSuite/v3/data/replay.csv). The release review reproduced the historical replay and witness files byte for byte, covering 24,028,800 observations with 59,799 independent BestFraction checks. [Release digests](SHA256SUMS) cover the updated package documentation.

## Release review of DR128 Binary division

**PASS within the reviewed warmed cases.** The [one-CPU](../../../benchmarks/CompetitiveSuite/v3/data/operators.csv) and [two-CPU](../../../benchmarks/CompetitiveSuite/v3/data/operators2.csv) short phase-two runs showed 226.68 → 260.42 ns (+14.89%) and 226.99 → 319.75 ns (+40.87%) for Dyadic/Divide. The [earlier long run](../../../benchmarks/CompetitiveSuite/v3/data/long.csv) did not include that cell. Both [traces](../../../benchmarks/CompetitiveSuite/v3/data/scalar-trace.csv) show 256 exact divisions, zero fallback and no CertifiedWindow entry.

Here **r is beta.4 time divided by beta.3 time**. The cells show the median of process medians, in ns per prepared division. Each pair alternates version order across launches. The review uses approximate 95% Student intervals on log ratios. The new primary criterion requires the upper bound ≤1.05 on both affinities, identical output words and preserved allocations.

| Default runtime | Process pairs | beta.3 | beta.4 | r [95%] | Speedup 1/r | Decision |
| --- | ---: | ---: | ---: | --- | ---: | --- |
| CPU 4, initial | 5 | 228.150 | 227.874 | 1.019 [0.962, 1.079] | 0.982× | Inconclusive |
| CPU 4, confirmation | 10 | 18.878 | 18.883 | 0.999 [0.991, 1.007] | 1.001× | Pass |
| CPUs 4 and 12, initial | 5 | 18.650 | 18.653 | 1.001 [0.990, 1.012] | 0.999× | Pass |

A single CPU sometimes stayed in slower JIT tiers through calibration and several measured iterations, even after 1.2 seconds of setup work. The initial interval crossed 1.05. We retained that block and used the one planned confirmation with six seconds of work and a scheduling gap. Both versions allocated 0 B/op and returned identical words. In a separate [startup probe](../../../benchmarks/CompetitiveSuite/beta4-review/startup.csv), the first batch took about 1.2 ms in both versions. Sustained throughput arrived after roughly two seconds on one CPU and 0.22 seconds on two. A short command can finish before that transition. No production change was made during review.

All seven warmed controls on two CPUs met their 1.10 limit. On one CPU after extended setup, three intervals still crossed 1.10 (DR64Binary Dyadic/Divide, DR128Binary Repeated/Add and DR128Binary Small/Divide). Their point estimates were 1.004, 1.004 and 0.865. These results leave uncertainty about secondary cases. The original 96-case basic panel had median r = 1.0548 at 7 ms, above 1.03. Longer [15 ms](../../../benchmarks/CompetitiveSuite/v3/data/controls/pairs.csv) and [27 ms](../../../benchmarks/CompetitiveSuite/v3/data/control2/pairs.csv) panels yielded 1.0075 and 0.9993. No new allocations appeared on zero-byte paths.

[Protocol and exclusions](../../../benchmarks/CompetitiveSuite/beta4-review/README.md) · [Results and controls](../../../benchmarks/CompetitiveSuite/beta4-review/summary.csv) · [Process statistics](../../../benchmarks/CompetitiveSuite/beta4-review/processes.csv) · [All intervals](../../../benchmarks/CompetitiveSuite/beta4-review/samples.csv)
