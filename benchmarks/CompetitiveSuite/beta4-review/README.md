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
