# Accuracy and performance

[Choosing a numeric type](choosing-a-number/README.md) · [Practical applications](use-cases/README.md) · [Performance, accuracy and memory](benchmarks/beta4/README.md)

The beta.4 report separates warmed sums, short operator runs and storage costs. The earlier measurements below retain their original scope.

On the twelve common-source workloads, DRNumber64 returned eight exact results and DRNumber128 returned ten. The wider type met the tolerance in all twelve cases. The narrower type exceeded it on offset covariance and variance, and rejected the wide-exponent input. Arbitrary-precision rationals preserved every result. Binary128 reached the tolerance on all cases, with two exact results.

DRNumber64 returned the exact shared-denominator sum faster than either arbitrary-precision implementation in the measured numeric source-to-result task. For offset covariance the same type needed substantially more time than either and missed the tolerance. DRNumber128 computed the exact covariance, while decimal and native binary128 reached the tolerance sooner. These observations apply to the supplied operand shapes.

See the [README tables](../README.md) and [per-task measurements, environment and replay](benchmarks/README.md).
