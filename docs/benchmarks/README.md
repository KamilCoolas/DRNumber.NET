# Competitive benchmark evidence

[Choosing a numeric type](../choosing-a-number/README.md) · [Practical applications](../use-cases/README.md) · [Performance, accuracy and memory](../benchmarks/beta4/README.md)

The [application panel](applications/README.md) adds direct Rationals and
PeterO.Numbers comparisons and complete GMP output export for two sum workloads.
The original panel below retains its own workload, denominator and timing contract.

Run `bash scripts/competitive.sh` on Linux x64 with GCC, GMP development headers, quadmath, pkg-config, Python 3.11+ and the pinned SDK. Each run creates a new directory under `.artifacts` with numerical and memory audits, BenchmarkDotNet logs, reports and CSVs. Use `--audit-only` for the two audits. Run `python3 scripts/check-panel.py` to validate the published tables, iteration medians, eligibility, projections and CSV checksums.

The common-source records describe rational addition, unit conversion, ratio, decimal invoice, mixed ratio, shared and changing denominator sums, dot product, population covariance and variance, wide exponent and cancellation. The [workload definitions](../../benchmarks/DRNumber.Benchmarks/CompetitivePanel.cs) specify the actual operands and kernels. Neumaier compensates reductions of already rounded terms or products. Floating statistical controls use centered formulas. The custom BigInteger rational and native GMP cross-check all twelve complete rational answers during the audit. Rationals is used only in validation.

| Evidence | Contents |
| --- | --- |
| [Accuracy](competitive-accuracy.csv) | Exact rational equality, tolerance, normalized error and log2 error, input preservation, correctly rounded DRNumber results, retained numeric operand payload |
| [Prepared](competitive-prepared.csv) | Arithmetic on preconverted operands with reusable state |
| [Source conversion and calculation](competitive-complete.csv) | Convert common numeric records, calculate the result, return the method's numeric output |
| [Iteration samples](competitive-samples.csv) | Per-operation times of the retained BenchmarkDotNet result iterations |
| [Projections](competitive-projections.csv) | Finite comparisons by time/error and time/known payload among tolerance-eligible cases |
| [Native memory](native-memory.csv) | Requested bytes and peak extra live allocation for the native shim and GMP during each phase |

The 436 input slots count both arrays, including 116 auxiliary zeros. Exactness compares the decoded result with the exact reference rational. The normalized error is `abs(observed - exact) / max(1, abs(exact))`. The log column distinguishes a small nonzero error even when its binary64 display underflows to zero. The tolerance is 10^-12. The input 2^1100 lies outside the ranges of double, Neumaier double, decimal and DRNumber64. Both timing CSVs and projections exclude those cases.

Managed allocation traffic is bytes per invocation from MemoryDiagnoser. Native allocation hooks measure requested native payload, including temporary extra live bytes. Retained operand sizes count numeric payload and exclude allocator metadata. Managed BigInteger retained size is unmeasured. These data do not measure process peak memory. Native kernels include the managed/native call. Timed GMP operations return low numerator and denominator words. Extracting a complete canonical rational into managed code occurs in the accuracy audit only. Neither timing phase parses text or performs JSON or binary serialization. Separate lifecycle workloads are available in the benchmark project.

## Recorded run

Local Linux x64, Ubuntu 26.04.1 LTS, AMD Ryzen 7 9800X3D (8 cores, 16 logical CPUs), .NET SDK 10.0.405, .NET runtime 10.0.16, x64 RyuJIT, BenchmarkDotNet 0.15.8, GCC 15.2.0, GMP 6.3.0, Ubuntu libquadmath0 16-20260322-1ubuntu1.1. Binary128 uses GCC `__float128`. Double, decimal and BigInteger use the specified .NET runtime. One launch, three warmups, five measurement iterations at a target of 40 ms, with the harness pinned to logical CPU 6. Other local validation ran concurrently. Short runs and host load limit timing precision. CSVs report medians, means, standard deviations, BenchmarkDotNet confidence-interval half-widths and retained iteration counts.

## Beta.3 candidate

See [reliability and resource measurements](beta3/README.md) for the paired beta.2/beta.3 panel, new controlled-path experiment, parsing and cancellation probes, and fresh competitive audit data.

## Original twelve-workload panel

Eight methods evaluate twelve workloads from the same rational source records. Exactness uses rational equality. The tolerance is an absolute error divided by `max(1, abs(exact))` of at most 10^-12. Unsupported inputs count toward the twelve tasks and cannot pass either test.

<!-- panel-start -->
| Method | Inputs preserved / 436 | Exact / 12 | Within tolerance / 12 | Unsupported |
| --- | --- | --- | --- | --- |
| double | 121 | 1 | 8 | 1 |
| double + Neumaier | 121 | 2 | 9 | 1 |
| decimal | 123 | 1 | 11 | 1 |
| DRNumber64 | 338 | 8 | 9 | 1 |
| DRNumber128 | 436 | 10 | 12 | 0 |
| Native binary128 | 122 | 2 | 12 | 0 |
| Managed BigInteger rational | 436 | 12 | 12 | 0 |
| GMP rational | 436 | 12 | 12 | 0 |

Median time per numeric source-to-result task (ns).

| Task | double | double + Neumaier | decimal | DRNumber64 | DRNumber128 | Native binary128 | Managed BigInteger rational | GMP rational |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| decimal-invoice | 51.2 | 56.7 | 184.6 | 270.7 | 502.0 | 169.3 | 312.0 | 293.4 |
| shared-sum | 2,280.0 | 2,442.3 | 8,982.6 | 8,249.8 | 11,806.0 | 3,672.3 | 12,786.5 | 8,853.3 |
| dot | 2,605.4 | 2,413.2 | 13,534.8 | 17,540.8 | 24,365.6 | 5,242.6 | 20,873.9 | 14,342.8 |
| covariance | 1,531.3 | 1,529.1 | 7,667.1 | 428,284.1 | 21,216.5 | 3,818.8 | 32,623.0 | 13,920.2 |
<!-- panel-end -->

DRNumber64 preserved the exact shared-denominator sum and finished sooner than both arbitrary-precision methods in this run. On offset covariance it missed the tolerance and took longer than either. DRNumber128 returned the exact covariance. Decimal and native binary128 met the tolerance in less time.

Input preservation counts 436 slots, including 116 auxiliary zeros. The timing table reports median nanoseconds for converting numeric source records and calculating a result. Prepared arithmetic, dispersion, allocation traffic and retained operand sizes are reported separately. GMP computes the complete rational internally and returns low words to the timed caller. The accuracy audit separately extracts the complete result. The managed exact competitor is a custom BigInteger implementation. In this panel, Rationals 2.3.0 serves as a test reference. [Benchmark methods and CSV evidence](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/benchmarks/README.md)

### Beta.2 application benchmarks

The separate beta.2 panel directly benchmarks Rationals 2.3.0, PeterO.Numbers ERational 1.8.2 and GMP alongside the DRNumber types and other controls. It measures two sums on Linux x64 with .NET 10 and a Ryzen 7 9800X3D. The shared-denominator profile uses 64 operands and the changing-denominator profile uses 16. Both DRNumber types returned the exact shared sum, 2510/1009. They represented all 16 changing-denominator inputs exactly and rounded the final sum, whose exact denominator is 148 bits. Rationals, ERational and GMP returned both sums exactly. All ten methods met the normalized error tolerance of 10^-12 on both profiles.

| Method | Shared denominator (µs) | Changing denominators (µs) |
| --- | ---: | ---: |
| DRNumber64 | 6.940 | 91.311 |
| DRNumber128 | 10.305 | 21.835 |
| Rationals | 3.434 | 3.806 |
| ERational | 10.974 | 44.196 |
| GMP | 6.838 | 1.671 |

The table shows median source-to-result times, including operand conversion. Rationals was faster than both DRNumber types in both profiles. GMP and DRNumber64 had close medians on the shared sum. GMP was faster than both DRNumber types on changing denominators, and ERational was faster than DRNumber64 on that profile. The full results include prepared arithmetic timings, raw samples, dispersion and allocation data. [Application benchmark methods and results](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/benchmarks/applications/README.md)

A separate experiment used fresh processes and three repetitions per method and dataset to estimate retained managed heap after full garbage collection. For arrays of one million equivalent small-integer fractions, the measured deltas were about **8 MB** for DRNumber64, **16 MB** for DRNumber128, **32 MB** for Rationals and **79.86 MB** for ERational. These figures cover the populated arrays and their reachable values relative to a warmed baseline. The experiment ran no reductions, so it provides no estimate of arithmetic working memory. [Retained operand measurements](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/benchmarks/applications/retained-operands.csv)
