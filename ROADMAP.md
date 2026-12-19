# Roadmap

## 0.9.0-beta.3 candidate · Reliability & Resource Control

- Explicit parsing and exact-state budgets, cancellation, accepted-prefix reporting and browser lab are available for review.
- Complete platform, security, performance and reproducibility gates before release.
- Review the added API names, limit semantics, cancellation boundaries and status contracts before stabilizing them.

## Next milestone · High-Throughput Numerical Processing (beta.4)

Profile allocation and denominator growth on large heterogeneous streams. Prioritize shared-denominator and repeated-denominator grids, partition-local exact reductions, fixed-width arithmetic and locality. Evaluate streaming and Span ingestion, reusable buffers and concurrency overhead before choosing new public APIs. Explore SIMD only where it preserves the exact stored-value contract. Track end-to-end source materialization and final rounding independently.

## 1.0 readiness

Freeze the wire format only after compatibility, canonicalization and both rounding policies pass the six-platform matrix. Follow SemVer for public API changes. Preserve source, binary and data compatibility in stable minor and patch releases; mark deprecated signatures obsolete and document migrations before removal in a major release. Maintain .NET 10 platform coverage, reproducible packages, a documented supported-version policy, private vulnerability reporting and explicit numerical contracts. The maintainer must approve the public API freeze, platform support windows, and release policy before 1.0.
