# Competitive benchmark evidence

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
