# Release review of DRNumber128 division

## Protocol fixed before collection

Reproduce the two short phase-two signals for prepared DR128Binary Dyadic/Divide and decide separately on warmed performance. Keep the original [gates](../v3/GATES.md), including the 1.03 basic-panel median limit and zero-byte paths. These controls cannot substitute for that panel.

Use Linux x64, the pinned Release SDK, BenchmarkDotNet 0.15.8, a single logical CPU and the same CPU plus its SMT sibling. Obtain the sibling from sysfs. Verify the child mask, priority, loaded library SHA-256, inputs and 256 output words outside timing. The same phase-one Operators implementation generates 512 operands with seed 20261226, stores each result, returns the array and declares 256 operations per invocation. Divide elapsed ns by BDN's operation count once. Include neither construction nor canonical export.

* **Short A1** uses the phase-two defaults, one launch per cell, four warmups and five measured iterations targeting 12 ms. Repeat the suspect in three independent pairs for each affinity. This is diagnostic.
* **Warm A1** uses five independent pairs per affinity for the suspect. Include three pairs of DR128Best and DR64Binary Dyadic/Divide, DR128Binary Repeated/Add, DR64Best Small/Add and DR128Best Large/Divide. Include DR128Binary Small/Divide and Large/Divide from the outset given the short-run instability. Alternate version order AB, BA, AB, BA, AB. Each child runs the selected method for at least 1.2 s in setup before calibration and six warmups. Measure twelve iterations targeting 160 ms. Keep all samples. Unroll factor one, no overhead subtraction or outlier removal, ordinary priority, separate processes.
* **Diagnostics** isolate startup and JIT transitions. Repeat short and warm primary cases with tiering on and PGO off (A3) and tiering off (A4), one pair per setting and affinity. Inspect first-batch costs and code tiers separately. Never replace A1 with a diagnostic.
* Report ns/op, median, mean, MAD, sample SD, nearest-rank p95 of iteration means, dispersion across process medians, managed B/op and GC collections. For each pair use r = beta.4 process median / beta.3 process median. Use exp(mean(log r) ± t(0.975, n−1) SD(log r)/√n) and reciprocal geometric mean for speedup. The unit of replication is a pair of processes. Keep affinity, job, case and block separate.
* **Review rule** requires the upper approximate 95% bound ≤1.05 for the main case on both warm A1 masks, identical words and preserved allocations. A lower bound above 1.05 on either means regression. A crossing or inadequate evidence means inconclusive. Run just one independent confirmation block of ten alternating pairs on each inconclusive mask, keep both blocks and decide on the confirmation separately. No retries for unfavorable times. Check secondary cases against 1.10. Investigate reproducible startup penalties separately. Keep failed attempts and logs in separate directories.

## Replay

From a clean checkout of this revision with the beta.3 base available, use an empty output path outside any solution. Set the first logical CPU to a member of an available SMT pair.

```bash
python3 benchmarks/CompetitiveSuite/beta4-review/run.py "$(mktemp -d)/series" 4
```

Local logs and dotnet --info can contain machine paths. Share only the reviewed tables.

## Stabilization check fixed before confirmation

The first single-CPU pair changed speed within Actual iterations in both versions after 1.2 s of setup, calibration and six warmups. This violates the steady-state assumption irrespective of the sign of the ratio. Complete and report the entire original block. Treat a greater than twofold range within a warmed primary process as insufficient evidence. Use the single planned ten-pair confirmation block with 6 s of setup work and a 250 ms scheduling gap before calibration. Include the same controls in the first three confirmation pairs. Keep the two-CPU initial block unchanged. Any unresolved transition in confirmation leaves the result inconclusive. Collect startup traces for seven seconds to cover the transition.

## Provenance and diagnostics

Linux x64, Ubuntu 26.04, AMD Ryzen 7 9800X3D, eight physical cores with SMT (16 logical CPUs), performance governor. CPU 4 and its sibling 12 were available. Separate correctness and build work used other cores during part of the collection. The host was shared. SDK 10.0.405, .NET 10.0.16, RyuJIT, BenchmarkDotNet 0.15.8, Rationals 2.3.0 and PeterO.Numbers 1.8.2. Release, Concurrent Workstation GC and default ReadyToRun settings. A1 clears runtime overrides. A3 enables tiering with TieredPGO=0. A4 sets TieredCompilation=0. Every child reports its own CPU mask, base priority and loaded DLL digest. The absolute module path is checked locally and excluded from publication.

| Product | Loaded Release DLL SHA-256 |
| --- | --- |
| beta.3 | `33545b600b315c83c3f52dc9cd461fb1a65b19c058452a69d2a477f7a72145b6` |
| beta.4 | `305f8b480359db66ab3da1be7d92ac354a8daf0a4f2162118a0d185472809385` |

The initial beta.3 [short preflight](excluded.csv) failed the DLL identity check. BDN rebuilt the project under its own artifact path. A direct DLL reference then failed compilation of the generated project (CS0246, no measurements). The accepted runs use exact package references and separate local feeds. The first single-CPU series stopped at the reserved confirmation directory after the fifth pair. Collection resumed in a fresh directory with the longer setup. No valid pair was replaced. The timing method, generator and output array are unchanged. The review driver adds per-method setup, post-run receipts and separate startup probes to disposable copies.

The independent [scalar audit](../v2/ScalarCheck.cs) matched [all 320 original checks](../v2/evidence/check.csv) on both libraries. Each process hashes the ordered 512 source ratios and the 256 stored output words. The [original trace](../v3/data/scalar-trace.csv) records 256 exact divisions with no fallback or certified search for either version.

## Local validation

The review reran the [differential replay](../v3/replay.py) against both exported public trees. Both [24,028,800 observations including 59,799 independent BestFraction checks](../v3/data/replay.csv) and [the witness file](../v3/data/witness.csv) reproduced the existing CSVs byte for byte. The optimized and BigIntegerOnly audits covered both policies, 688 contract entries, 8/16-byte layouts, wire, JSON, Generic Math, resource budgets and cancellation. All 79 mutation checks detected their targets. A fresh package consumer and the Linux x64 Native AOT example passed.

The [release digests](../../../docs/benchmarks/beta4/SHA256SUMS) cover two independent clean builds. Compared with [phase two](../v3/data/packages.sha256), only the packaged README and changelog changed. DLL, portable PDB and symbol package reproduced byte for byte. The library has no runtime NuGet dependencies.

## Results

**PASS for the warmed primary case on this host.** The [release report](../../../docs/benchmarks/beta4/README.md) includes the full basic-panel context, effect sizes and limitations. The [summary](summary.csv) separates all blocks and CPU masks. The [pairs](pairs.csv) use beta.4 / beta.3. Single-pair diagnostics have no interval. [Process statistics](processes.csv) include p95 of iteration means, allocation and collection counts. [Workload samples](samples.csv) retain Jitting, Pilot, Warmup, Actual and Result stages as emitted by BDN. Use Actual once for the timed data. The BDN targets were 12 and 160 ms. Actual durations vary, particularly across tier changes.

The A1 short runs gave r = 1.004 [0.951, 1.059] on CPU 4 and 0.913 [0.521, 1.599] on CPUs 4 and 12. Neither supports a precise conclusion for short processes. The original single-CPU setup left tier transitions in the timed data. Its five-pair interval crossed 1.05. Ten confirmation pairs gave r = 0.999 [0.991, 1.007]. The two-CPU warm block gave r = 1.001 [0.990, 1.012] over five pairs.

### Startup

[Separate probes](startup.csv) run the same method once (256 divisions), then in 350 windows of about 20 ms. Times exclude process launch and input setup. The first call includes JIT work. The transition estimate is the start of the first five consecutive windows below 40 ns/op, rounded to the nearest window. This descriptive marker has no role in the release threshold.

| A1 | First batch beta.3 / beta.4, ms | First five windows, median ns/op | Transition, seconds | Last 50 windows, median ns/op |
| --- | ---: | ---: | ---: | ---: |
| 4 | 1.164 / 1.174 | 228.73 / 229.15 | 2.02 / 2.04 | 18.91 / 18.88 |
| 4,12 | 1.200 / 1.169 | 230.63 / 231.24 | 0.22 / 0.22 | 18.89 / 19.35 |

[Separate JIT listings summarized by method](jit.csv) show Tier 0, instrumented Tier 0 and Tier 1 on A1. On CPU 4 the Boolean Divide body sizes were 1,069, 1,176 and 644 bytes in both versions. Size alone cannot establish instruction identity. A3 retained the delayed transition on one CPU. With tiering off (A4), the first batch there cost 4.275 / 4.354 ms, followed immediately by approximately 22 ns/op. The two-CPU A4 beta.4 startup trace was noisy, reaching 39.22 ns/op over its last 50 windows versus 22.09 for beta.3, even though its separate warm BDN pair was 22.08 versus 21.96. This isolated diagnostic cannot establish a repeatable effect. These diagnostics are consistent with a warmup effect. They cannot reconstruct the exact JIT events of the original runs. A short command can finish before reaching steady throughput. We found no repeatable version-specific startup penalty in these samples. Measure startup separately from a long-lived service.

Run `python3 benchmarks/CompetitiveSuite/beta4-review/verify.py` from the repository root with Python 3.11+ and assertions enabled to recompute the comparisons. A successful integrity check means the reported decisions match the data.
