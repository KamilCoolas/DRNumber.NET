# Public API

The [signature contract](../tests/DRNumber.CompatibilityTests/public-contract.txt) includes parameter types, optional arguments and implemented interfaces.

| Area | Finding and interpretation |
| --- | --- |
| Names and widths | The widths share the same arithmetic, conversion, exactness and text families. Width-specific word types and the overloads for widening and narrowing are intentional. |
| Generic Math | For each width `T.IsPositive(T.Zero)` is true in a constrained generic caller. The instance `IsPositive` is strict. Generic `Sign` uses the existing `Signum` classification. The supported conversion matrix covers checked, saturating and truncating ingress and egress. |
| Casts and exactness | A checked generic conversion may round and a `Try*Exact` contract checks representability. A zero denominator in fraction construction is a caller error even in `TryFromFractionExact`. Review the exception behavior of exact arithmetic separately from representability. |
| Overloads | A typed string, character span or byte span makes parsing intent explicit. Pass `NumberStyles` only for styled decimal text. An unsupported style flag throws even from a Try overload. Provider-free raw format is portable across cultures. |
| Remainder | `%` uses a truncating quotient with exact intermediate arithmetic. The sign of a nonzero exact remainder follows the dividend. A zero divisor throws. `Remainder` exposes the explicit rounding policy. |
| Wire and spans | `R`, JSON raw words, and big-endian payloads preserve nonzero aliases. Comparison and hashing use numerical values. A read requires exactly one payload and a write needs at least one payload's worth of space. UTF-8 validates byte sequences before parsing. |
| Accumulator ownership | Only the owner may mutate an `ExactAccumulator` or `ExactMoments`. Synchronize concurrent access externally. Partitions can be built independently and then merged. Self-merge doubles the accumulated contribution. Clear resets the results and may retain working storage. |
| Statistics | Snapshot a builder before sharing the immutable values. Quantities with insufficient or degenerate data are nullable in a summary. Standalone statistics have their existing checked preconditions and documented exceptions. |

[Generic Math](GENERIC-MATH.md) · [Interchange format](FORMAT.md) ·
[Exact batches](EXACT-BATCH.md) · [Resource limits](RESOURCE-LIMITS.md)
