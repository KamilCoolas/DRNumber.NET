# Competitive suite, pilot 1
Source target KamilCoolas/DRNumber.NET ebd8dbf8718da282450f14adfe74437face9ac80.
No production edits. Frozen before the main numerical run.

1. Generate 1,000,000 nonzero pairs in twelve prespecified strata with replacement. Count the left side as the input panel. Right operands are separate draws. No zero padding. Sample counts and exact generator in census.py. First 80% development and last 20% verification from a separate seed. No tuning on the verification split.
2. Compute +, -, *, / over the source rationals before rounding. Report exact representability of each target and counts for which BOTH operands AND the target fit, by stratum, split and operation. A fitting target alone is insufficient to imply an exact computation. This is format coverage, independent of policy, not measured implementation accuracy. Do not rank formats on pooled frequencies. Decimal is System.Decimal, binary128 is IEEE. Arbitrary precision fractions are the exact mathematical reference.
3. Independently validate the fit rules and reconcile recorded data. Emit deterministic fixtures for a .NET check on the real types. Actual output errors, unsupported, per-policy rounding, and execution time require separate measurements.
4. Benchmark operators and source construction on heterogeneous changing inputs. Freeze input distributions before inspecting results. Compare common fixed-width and rational outputs separately. Do not infer end-to-end speed from operator timings. Report failed or incomplete runs.
5. Existing beta.3 observations are descriptive, separate from new trials. No performance edits until the cause is isolated. Publish unfavorable outcomes as well.
