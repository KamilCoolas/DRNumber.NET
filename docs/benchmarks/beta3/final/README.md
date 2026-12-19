# Final local release measurements

The second validation pass used the same Linux x64 host and SDK as the candidate panel. The production library and NuGet metadata were unchanged. All benchmark additions are confined to the benchmark project. Timed methods use typed delegates to the existing benchmark implementations. Each case runs in a separate process pinned to logical CPU 6, with twenty measured intervals after calibration and warm-up. Tables report median, nearest-rank P95, median absolute deviation, range, throughput and managed allocation traffic. This suite is a repeatable local timing panel, distinct from the original BenchmarkDotNet methodology.

Each process has a 256 MiB managed heap setting, a 45-second deadline, and a 512 MiB sampled RSS watchdog with a 10 ms polling interval. The watchdog terminates the child normally when possible. This is a practical process guard and cannot enforce instantaneous kernel-level RSS limits. No watchdog threshold was exceeded in the completed panels. Maximum sampled RSS was 62.7 MB for competitive and geometry timings and 58.6 MB for the percentile resource panel. The larger initial mixed-256 accuracy trial was stopped when it exceeded the intended time budget; the bounded mixed-64 fixture completed. No system libraries, core dump settings, or OS configuration were changed.

## Competitive timing and accuracy

`isolated-timing.csv` contains 7,240 observations across 362 cases, including prepared/full original competitive methods, the two original application workloads, six expanded application shapes and three geometry profiles. The expanded application audit contains 60 rows. All ten methods meet the 10^-12 tolerance on all six expanded shapes; DR64 and DR128 return the exact source result in five, while arbitrary-precision methods return exact results in all six. Eligibility for each original competitive method remains based on its independent accuracy audit. Ineligible timings remain visible with the exactness and tolerance flags. Unsupported methods are omitted from timing, preserving their recorded status in the audit. GMP in the expanded application panel exports a canonical fraction; the original competitive panel continues using its historical digest contract.

Selected prepared median times, in microseconds per task:

| Fixture | DR64 | DR128 | BigInteger rational | Rationals | ERational | GMP |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Shared 1024 | 37.36 | 65.38 | 68.73 | 26.06 | 173.91 | 35.64 |
| Changing 64 | 157.48 | 77.88 | 68.73 | 14.09 | 611.45 | 3.54 |
| Mixed 64 | 7.62 | 9.80 | 7.37 | 9.10 | 61144.40 | 2.32 |

Mixed-64 is particularly expensive for the ERational reduction used by the panel. This fixture remains available, and the results are retained. The complete sources and both phases for all implementations appear in the raw and summary CSV files. These measurements do not establish that one representation wins across all workloads.

## Offset statistics and geometry

For the 32-pair offset covariance fixture, DR64 prepared median/P95 are 175.82/185.51 µs, while DR128 measures 11.05/11.15 µs. DR64 fails the source tolerance in this fixture because the stored coordinates differ from the original; DR128 preserves the exact result. The independent computation on the stored operands agrees with each DR encoding. For the isolated final conversion of the exact stored-operand covariance, DR64 measures 111.04 µs median and DR128 0.137 µs; variance final encoding is 103.94 µs versus 0.132 µs. The separate diagnostic build reports `big-integer-fallback` and `big-integer-exponent-sweep` for DR64 and `fixed-exact` for DR128 in both cases. This isolates an existing encoding cost and illustrates why the two widths have different eligibility and timings. No new arithmetic optimization is required for this release because the previous implementation has the same numerical contract, and an alternative search would need independent validation.

Geometry includes orientation, in-circle and segment intersection on ordinary, billion-offset and degenerate integer configurations. The tested signatures are checked against known signs and intersection results. The existing independent geometric reference tests also passed.

## State and memory

The isolated diagnostic process compares each accepted prefix of both sum implementations. It records maximum reduced numerator and denominator bits, aggregate state bits, reusable limb-array capacities, managed BigInteger backing-array payload, and the largest independently reconstructed denominator-reduced cross product or unreduced sum by bit length. In the 1,024 changing-denominator fixtures, both widths have 5,620 numerator and 5,627 denominator bits, 11,247 aggregate bits and 5,627 reconstructed maximum intermediate bits. The legacy reusable limb arrays retain 5,120 payload bytes after `Clear()`. Controlled state retains 1,408 backing-array payload bytes at completion and zero after `Clear()`. Reflection is used only in the benchmark executable and excludes object headers; these measurements are specific to .NET 10.0.16 and the implementation under test.

`isolated-live-heap.csv` measures each accumulator alone in its own process without a retained input array. Samples after a forced collection every 32 elements give observed live managed memory including the runtime harness. For the 1,024 changing-denominator fixture, the observed peak is 64,448 bytes (DR64 legacy), 74,864 bytes (DR64 controlled), 64,648 bytes (DR128 legacy), and 74,936 bytes (DR128 controlled). These periodic measurements do not capture every temporary object inside a BCL call. Transient BigInteger scratch allocations and instantaneous peak live managed memory remain unobservable using this harness; structural limits, allocation traffic, sampled live memory and reconstructed scalar intermediates are reported separately.

A diagnostic-only trace build recorded 348 previous arithmetic workload cases, containing 67 `big-integer-fallback` markers, six `arithmetic-big-integer`, ten `big-integer-window` and four `format-big-integer`. `trace-path-counts.csv` contains all 1,442 path markers and explicit empty cases. The counts concern only instrumented paths, not all BigInteger allocations or all internal fallbacks. Trace timings are excluded from the timing evidence and the package build does not define the trace compilation symbol.

## Resource percentiles and cancellation

`resource-percentiles.csv` contains 960 independent process observations (48 cases × 20), covering six shapes at 1,024 elements and the common denominator at 10,000 and 1,000,000 elements. All 640 full batches succeed and all 320 restrictive batches stop at the required prefix. Selected controlled update medians/P95, in milliseconds:

| Fixture | DR64 median / P95 | DR128 median / P95 | Managed allocations, DR64 / DR128 |
| --- | ---: | ---: | ---: |
| Shared 1024 | 0.378 / 0.395 | 0.406 / 0.417 | 0 / 0 B |
| Changing 1024 | 15.712 / 15.773 | 15.755 / 15.791 | 1,845,448 / 1,845,448 B |
| Shared 1,000,000 | 346.696 / 350.273 | 377.777 / 389.082 | 0 / 0 B |

The pinned-CPU one-million-element timing is slower than the preliminary unpinned panel. It is a different measurement environment; the newly matched legacy and controlled rows provide the relevant within-run comparison. All complete and restrictive states are retained in the raw CSV.

Twenty active cancellation observations per width successfully preserve the accepted prefix. With a timer scheduled for 5 ms, median end-to-end time is 11.49 ms for DR64 and 11.83 ms for DR128, and P95 is 12.05/12.69 ms. Median callback-to-return latency is 72.85/82.55 µs. These values include scheduling uncertainty and do not guarantee any maximum cancellation latency. Earlier pre-cancelled and parsing measurements remain in the parent directory.

## Replay

Build the benchmark assembly in Release and build the native competitor library with the existing `scripts/competitive.sh --audit-only`. The following commands assume `DLL` and `NATIVE` point to the release assembly and directory of the locally compiled native library, respectively, and `OUT` is a new writable directory. `EVIDENCE` points to `docs/benchmarks/beta3`.

```sh
LD_LIBRARY_PATH="$NATIVE" dotnet "$DLL" --application-expanded-audit > "$OUT/expanded-accuracy.csv"
LD_LIBRARY_PATH="$NATIVE" dotnet "$DLL" --application-expanded-memory > "$OUT/expanded-native-memory.csv"
python3 scripts/final-validation-panel.py "$DLL" "$OUT" --native-dir "$NATIVE" --evidence "$EVIDENCE"
python3 scripts/final-validation-panel.py "$DLL" "$OUT" --native-dir "$NATIVE" --evidence "$EVIDENCE" --supplement
python3 scripts/final-validation-panel.py "$DLL" "$OUT" --native-dir "$NATIVE" --evidence "$EVIDENCE" --cancellation-only
python3 scripts/summarize-final-validation.py "$OUT"
```

The separate `--diagnostics-only` option replays the memory and structural probes. For the trace, compile in an independent artifacts directory with `-p:DefineConstants=DRNUMBER_RESEARCH_TRACE`, then invoke `--paths` or `DRN_TRACE_ONCE=1` with `--isolated-timing offset-statistics covariance Encode64` (and the corresponding three methods). Never use that library binary to construct the release package.
