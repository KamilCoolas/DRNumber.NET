# Fixed-width binary division

The public methods and operators preserve the [format contract](FORMAT.md).
The optimization applies when both operands are stored in binary mode and
are nonzero. The existing dispatch still handles zero, divide by zero,
rational or mixed inputs, exact-or-fail methods and the BigIntegerOnly
comparison mode. Diagnostics are compiled out of release builds.

## Quotient and binary rounding

Decode each operand into an integer significand and a separate binary
exponent. The magnitude of their quotient is `(a / d) × 2^k`. Relative
binade selection aligns bit lengths and uses an integer comparison. Two
normal operands already have equal significand lengths, so a single
comparison gives the relative binade. The absolute binade determines the
binary quantum. For a subnormal result use the quantum of the least
subnormal directly, including the half-quantum case.

The rounded quotient uses one exact quotient/remainder calculation in that
quantum. A remainder larger than its complement rounds up. On equality an
odd retained significand rounds up. The dividend fits within 104 bits in
DR64 and 224 bits in DR128 because the integer quotient fits the stored
precision. A negatively shifted dividend is handled by shifting the divisor
instead. At or above half the least subnormal the shifted divisor has at most
one bit more than the numerator. The wide division helper skips leading
quotient limbs that are zero by its existing `high < divisor` precondition.
A significand carry adjusts the exponent. The existing overflow exception,
subnormal promotion and canonical zero rules apply.

## Exact and rounded rational results

Outside the conservative rational envelope, the two adjacent binary
values determine the outcome in both policies. Inside the envelope, powers
of two are separated from the significands. Exact rational packing uses
coprime odd significands, where necessary after GCD. An odd field with
length greater than the rational width cannot fit. With nonnegative field
capacities `ha` and `hd`, the interval `[k-ha,k+hd]` must intersect the
legal exponent interval. The packer retains exact binary precedence and
uses the lowest admissible exponent for a rational alias.
An inexact `Binary` result takes the binary candidate directly.

For `BestFraction`, an inexact rational candidate must fall between the
adjacent binary values. When both search exponents are legal, the
incumbent two-exponent restriction for equal-width fields applies to
the quotient's binade and its successor. At the lower boundary the
neighboring binary values are at most the lower power of two. A rational
candidate in this interval can move to the minimum rational exponent by
shifting its numerator without exceeding its denominator. At the upper
boundary the dual argument shifts the denominator to the maximum
exponent. Canonical alias restoration still spans the full legal interval.
The specialized DR64 search is retained for compact interior inputs.

The wide search brackets adjacent fractions at each eligible exponent.
It compares absolute distances with the binary scale factored out.
Rational candidates can require a large power of two in their error
denominator. Store that exponent separately. The difference between
relative search exponents is at most one, so two rational errors can be
compared with a single-bit adjustment to one cross-product weight.
Binary wins an equal error. Equal rational errors prefer the lower
canonical exponent, then the smaller magnitude. Clamped single-exponent windows can admit one shifted field beyond 128
bits using a wider first Euclidean step. Other unsupported targets
reenter the exact fraction search.
[Wide boundary admission and error bounds](WIDE-ROUNDING.md)
