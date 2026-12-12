# Exact reductions and batch statistics

`DRNumber64.Sum`, `DRNumber128.Sum` and the corresponding `DotProduct`
methods operate on the exact values stored in the input spans. A dot product
multiplies each pair exactly and sums the exact products. Both operations round
the final result once using BestFraction by default or Binary on request.
Sequential additions and multiplications can round at every operator.

```csharp
using DRNumber;

DRNumber64[] x = [DRNumber64.FromFraction(1, 3), DRNumber64.FromFraction(2, 3)];
DRNumber64[] y = [DRNumber64.FromInt64(3), DRNumber64.FromInt64(6)];

DRNumber64 sum = DRNumber64.Sum(x);                  // 1
DRNumber64 dot = DRNumber64.DotProduct(x, y);        // 5
bool fits = DRNumber64.TryDotProductExact(x, y, out var exactDot);
```

Empty spans produce zero. A dot product requires equal lengths.
`TrySumExact` and `TryDotProductExact` return false and zero when the state
cannot be represented exactly in the requested width. The rounding methods
use the usual overflow behavior. Arbitrary-precision export is available
through a reusable `ExactAccumulator`.

```csharp
var left = new ExactAccumulator();
var right = new ExactAccumulator();
left.AddRange(x.AsSpan(0, 1));
right.AddRange(x.AsSpan(1));
left.Merge(right);
var (numerator, denominator) = left.ToFraction();    // (1, 1)

left.Clear();
left.AddProducts(x, y);
bool fits128 = left.TryToDRNumber128Exact(out var wideDot);
```

`AddRange` and `AddProducts` append to the current exact state.
A length mismatch throws before mutation. `Merge` adds a source state
without changing it. Self-merge doubles the state. The same stored operands
produce the same reduced fraction and canonical final word in any valid
ordering or reduction tree. `ToFraction` exports the reduced exact state,
`TryToDRNumber64Exact` and `TryToDRNumber128Exact` probe exact encodability,
and the existing `ToDRNumber64` and `ToDRNumber128` methods round once.

## Paired statistics

`Statistics64.Summarize` and `Statistics128.Summarize` compute both means,
both population and sample variances, both covariances and the linear fit
from the same exact moment totals. The fit provides the slope and the fitted
value at the first x coordinate. The single-statistic methods retain their
dedicated execution paths and existing behavior.

```csharp
var fresh = Statistics64.Summarize(x, y, Rounding.Binary);

var moments = new ExactMoments();
moments.AddRange(x, y);
ExactMomentsSnapshot snapshot = moments.Snapshot();
var (xyNumerator, xyDenominator) = snapshot.SumXY;
BatchStatistics<DRNumber128> wide = snapshot.ToStatistics128();

moments.Clear();
moments.AddRange(x, y);
```

- A paired append takes equal-length spans and regards two empty spans as a
  no-op. `Count` is a checked 64-bit count. A count overflow or length
  mismatch occurs before mutation.
- `Clear` resets the count and totals and retains allocated accumulator
  capacity. `ExactMoments.Merge` appends the source exactly and keeps the
  first x of the resulting stream. Self-merge doubles the count and totals.
- `Snapshot` captures the count, first x and the five exact sums. Snapshot
  coordinates and totals export reduced fractions. An empty snapshot has
  zero totals and a null first x. Snapshot values survive clears and later
  appends to the builder.
- A summary requires at least one pair. Sample fields are null for a
  singleton. `FitLine` is null for zero x variance. Standalone `FitLine`
  continues to throw when the x variance is zero. When an output overflows,
  the summary throws under the same rounding contract as a standalone
  result.
- `ToStatistics64` and `ToStatistics128` reuse the exact totals and round
  each requested result width independently. Reordering rows preserves
  the totals and slope. The fitted value follows the first x of the resulting
  stream, so changing that coordinate can change that one output.

For `n` pairs, the centered x numerator is `n*Sxx - Sx*Sx` and the
centered cross numerator is `n*Sxy - Sx*Sy`. Population outputs divide by
`n*n`, and sample outputs divide by `n*(n-1)`. The slope divides the cross
numerator by the centered x numerator. The fitted value is
`meanY + slope*(firstX-meanX)`. The encoder sees each result only once.

## State ownership and working memory

The mutable accumulators require caller-owned access. Do not mutate a source
during a merge or snapshot. Immutable snapshots may be shared for concurrent
read-only queries. The library processes spans synchronously and never
retains a reference to their storage.

An admitted span prefix accumulates exact signed ticks on the first nonzero
operand's binary scale and denominator grid. Every tick magnitude is below
`2^46`. An input span has fewer than `2^31` elements, so signed products
and their subtotals fit in `Int128`. When a term does not fit the grid, the
already accumulated prefix enters the existing exact accumulator once and
the remaining terms follow its fixed-width or wide limb paths. Fresh
qualifying reductions can round without allocating an accumulator object.
Rare wide fractions and final encoding can allocate `BigInteger` storage.
Exact denominator growth and scale alignment can require memory beyond
the stored operand widths. Exactness concerns the stored values and their
products, including any earlier ingress rounding.
