# Wide rounding and bounded rational search

A nonzero magnitude is carried as `(n / d) × 2^scale`. Binary quotient
rounding and the incumbent exponent-window rules select the binary
candidate and bound the rational search. In an interior binade the
incumbent searches two exponents. A boundary binade uses one clamped
exponent. [Binary quotient contract](BINARY-DIVISION.md)

## Boundary admission and neighbors

A single clamped exponent shifts at most one of the two terms in the
target ratio. The wide path requires the shifted term's bit length plus
the rational field width to fit in 256 bits. In DRNumber128 the shifted
term can use 198 bits under this guard. The boundary specimens
use 132–170 bits and their quotient and remainder are recorded separately.

If the numerator is wide, the first Euclidean step divides it by the
narrow denominator. If the denominator is wide, the initial quotient is
zero and the same wide-by-narrow division follows the swap. When the high
limb is at least the narrow divisor the quotient exceeds 128 bits and
therefore exceeds the field limit. An oversized quotient clips to the
last admissible convergent. Otherwise the quotient and remainder seed the
existing bounded-neighbor recurrence with two operands at most 128 bits.

A wide Euclidean step with quotient one can use one subtraction. Both
numerator and denominator of the next convergent must fit before the
shortcut updates the recurrence. The other quotients and field-limited
predecessors and successors use the incumbent exact recurrence.

## Candidate error and packing

For a candidate `p/q`, the absolute difference between the two cross
products fits in the admitted two-limb distance. Comparing against binary
also requires a power-of-two weight. Length comparison accounts for this
weight before shifting. A length tie proves that the weighted error fits
because the opposite product is a 128-bit remainder times one candidate
field. The rational-vs-rational comparison can use the existing
three-limb exact product when a second field weight is necessary.

A binary candidate wins an equal error. Equal rational errors compare
the lowest admissible exponent, then magnitude. Continued-fraction
neighbors have coprime fields by the determinant invariant of the
recurrence. Canonical alias restoration extracts powers of two on the
selected value, with earlier computation for ties and any upper-window
admission check. No second GCD is required.

## High-scale sums and fallback

A bounded shared-denominator sum uses at most 63 numerator bits in
DRNumber128 before reduction. If the exact pack fails and the absolute
aligned scale exceeds 64, the rounded entry point tries the scaled
quotient directly. Its binary candidate is normal throughout the admitted
range. BestFraction can reuse the same rational search, and Binary uses
the binary candidate after the exact pack fails.

Other exponent gaps and unsupported widths continue
through the incumbent exact materialization. Exact-or-fail entry points
keep their existing exact admission. BigIntegerOnly bypasses the
public-operation fast paths.
