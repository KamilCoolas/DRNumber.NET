# Application benchmark evidence

This panel evaluates two application reductions. Shared-sum uses 64 inputs with denominator 1009. Changing-sum uses 16 inputs with distinct configured denominators and a larger exact result. The signed numerator is `(-1 if i % 5 == 0 else 1) * (2*i + 1)`. The source is independent of every competitor. The active denominator is 80 slots across the two tasks. All methods have 80 finite inputs and two finite outputs in this dataset.

## Contracts and fairness

- **Exact rational.** Managed BigInteger rational, Rationals 2.3.0, PeterO.Numbers ERational 1.8.2 and GMP each return a complete canonical rational. Rationals and ERational use a common-denominator addition when the current components share that denominator, and their native addition APIs otherwise. Final normalization is included. GMP reuses state for the prepared phase, exports all limbs of both components through a caller buffer, and materializes two BigIntegers for its managed output.
- **Fixed-format output.** DRNumber calls its exact-intermediate `Sum`, then encodes once under BestFraction. The published accuracy file records whether the output agrees with encoding the exact original sum. Double, Decimal and genuine GCC `__float128` use sequential accumulation. Neumaier compensates the already rounded double operands. Those methods have different numerical contracts.
- **Tolerance.** Eligibility requires exact rational `abs(observed - reference) / max(1, abs(reference)) <= 1e-12`. The table keeps true relative and normalized error as separate exact ratios. Input error compares the sum of stored operands with the original sum. Stored-to-result error compares the returned value against the exact sum of the stored operands. The latter is purely final encoding for DRNumber, and includes intermediate arithmetic error for the floating and Decimal reductions.
- **Phases.** Prepared arithmetic starts with converted operands and returns the numeric output above. Source-to-result includes array construction or native setup and conversion. Text parsing, serialization, first-use startup and file I/O are separate workload costs.

On the shared sum, DR64, DR128 and all four arbitrary-precision approaches return the exact 2510/1009. On the changing sum, the 16 inputs fit exactly in both DR widths. The true answer has a 148-bit reduced denominator, so only the four arbitrary-precision approaches return it exactly. All ten methods meet the declared tolerance on both workloads.

## Reproduce

Use the repository's pinned SDK with GCC, GMP development headers, quadmath, pkg-config, Bash and Python 3.11+. The timing harness uses BenchmarkDotNet 0.15.8. Rationals 2.3.0 matches the reference dependency. [Rationals API and package](https://www.nuget.org/packages/Rationals/2.3.0) · [PeterO API](https://peteroupc.github.io/Numbers/docs/index.html) · [PeterO.Numbers package](https://www.nuget.org/packages/PeterO.Numbers/1.8.2)

```sh
bash scripts/competitive.sh --applications-audit
taskset -c 6 bash scripts/competitive.sh --applications
bash scripts/application-scaling.sh
python3 scripts/check-applications.py
```

Choose an appropriate isolated logical CPU on your host. Each competitive run saves its exact outputs, native allocation probes and environment. The full run also saves raw iteration samples, uncertainty and managed allocation, with two launches, three warmups and five measured iterations per launch at a 100 ms target. The scaling script emits per-task throughput and managed allocation plus process-wide peak RSS for the whole sweep.

## Evidence files

| File | Contents |
| --- | --- |
| [Accuracy](accuracy.csv) | Active input preservation, exactness, errors as exact ratios and tolerance eligibility |
| [Timings and managed allocation](timings.csv) | Prepared and complete phases with median, mean, 99.9% confidence half-width and dispersion |
| [Samples](samples.csv) | All retained BenchmarkDotNet result iterations from both launches |
| [Native memory](memory.csv) | Retained allocated operand bytes, gross allocation and peak extra live native bytes |
| [Pareto projections](projections.csv) | Non-dominated latency/error and latency/known-payload points among tolerance-eligible rows |
| [Scaling](scaling.csv) | Diagnostic CLI sweep across 16 to 1,000,000 elements, separate from the BenchmarkDotNet panel |
| [Integrity checks](checksums.sha256) | SHA-256 digests of the published CSV files |

Inline operand payload excludes object headers; native retained operand bytes include native operand structs and their allotted GMP limb storage. Managed allocation is traffic rather than retained heap. Process RSS includes the runtime and all live state. Managed rational retained heap and accumulator capacity were not measured directly.

The recorded timing run used Linux x64, Ubuntu 26.04, AMD Ryzen 7 9800X3D, SDK 10.0.405, .NET 10.0.16 with x64 RyuJIT, logical CPU 6, GMP 6.3.0 and GCC with quadmath. See the [original panel](../README.md) for broader coverage with its own separate dataset definition and measurement boundaries.

## Recorded timings

Median nanoseconds per task. The raw timing file includes the corresponding allocations and uncertainty.

| Method | Shared prepared | Shared complete | Changing prepared | Changing complete |
| --- | ---: | ---: | ---: | ---: |
| Double | 295.5 | 1,253.5 | 89.0 | 356.1 |
| Double + Neumaier | 436.4 | 1,428.2 | 118.8 | 386.9 |
| Decimal | 1,381.8 | 6,134.5 | 355.0 | 1,562.5 |
| DRNumber64 | 2,525.5 | 6,940.0 | 90,674.1 | 91,310.8 |
| DRNumber128 | 4,257.4 | 10,304.9 | 20,330.2 | 21,835.4 |
| Managed BigInteger rational | 4,483.4 | 9,034.9 | 7,041.6 | 8,250.9 |
| Rationals 2.3.0 | 1,739.9 | 3,434.0 | 3,345.7 | 3,806.4 |
| ERational 1.8.2 | 6,775.9 | 10,973.7 | 42,644.3 | 44,195.7 |
| GMP | 2,808.8 | 6,838.2 | 688.8 | 1,671.4 |
| GCC binary128 | 576.0 | 2,549.3 | 148.0 | 688.1 |

DR64 returned the exact shared result at 2.53 µs prepared and 6.94 µs from source. Rationals was faster in both phases. DR64 allocated zero bytes during the prepared arithmetic and held 512 bytes of operand payload. ERational was slower in both phases, preserving the same exact result. GMP had a lower source-to-result median than DR64 on this fixture, with a small difference relative to its confidence interval.

On changing denominators, both DR widths meet tolerance. The 64-bit path takes 91.31 µs and allocates 56,216 managed bytes from source. The 128-bit path takes 21.84 µs and allocates 5,016 bytes, and Rationals and GMP return the exact result sooner than either. Decimal and binary64 are substantially faster when the measured tolerance is sufficient.

The separate 1,000,000-element scaling case measures 8,000,024 and 16,000,024 bytes at array allocation for DR64 and DR128. Each number includes a 24-byte array overhead on the tested host. The full scaling process reached 103,096 KiB resident memory. These figures apply to the CLI sweep, with operand, weight and baseline arrays live, and exclude BenchmarkDotNet execution.
