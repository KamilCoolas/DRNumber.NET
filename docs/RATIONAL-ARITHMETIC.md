# Fixed-width rational and mixed arithmetic

The [word format](FORMAT.md) stores a rational magnitude as
`(numerator / denominator) × 2^exponent`. The arithmetic entry points work
with the stored fields and pass a reduced fraction and a separate power of
two to the existing exact packers. Raw-bit inputs can use valid aliases with
common factors, even when operands produced by the codec are canonical.

## Addition and subtraction

After the binary kernel, the dispatcher checks for two rational operands
with matching stored denominators. Raw aliases with different stored
denominators follow the general path. Subtraction uses the same kernel
with the sign of the second operand reversed.

For an exponent gap of at most four, the kernel shifts the numerator
with the larger exponent and combines signed magnitudes at the smaller
exponent. A shifted term uses at most 32 bits in DRNumber64 and 62 bits
in DRNumber128. Including carry, the sum uses at most 33 or 63 bits.
Cancellation yields canonical zero before reduction. One GCD reduces the
nonzero magnitude against the shared denominator.

A larger gap proceeds through the incumbent small-ratio and arbitrary-precision
paths. The cap bounds both the shift and the sum, including inputs accepted
directly from raw bits. When a bounded DRNumber64 sum fails the exact pack
under Binary, the reduced ratio enters the existing binary quotient kernel
at its normal binade. DRNumber128 Binary supplies the reduced ratio
directly to the fixed-width encoder when the aligned scale is zero. The
other inexact sums enter the incumbent dispatch.

## Rational multiplication and division

With two rational operands, the dispatcher decodes the fields directly.
It inverts the second ratio for division and adds or subtracts exponents
as appropriate. Each coefficient contributes its trailing zeros to the
separate scale. Equal cross factors then cancel before the products, which
fit in 56 bits for DRNumber64 and 116 bits for DRNumber128. If either
product is one, coprimality is immediate. Otherwise the remaining GCD
handles nontrivial cross factors and factors inside raw aliases. Zero
operands use the general dispatcher, including the zero-divisor exception.

## Mixed arithmetic

A normal binary power of two acts as a signed scale factor. Multiplication
adjusts the rational exponent. Division subtracts exponents and swaps
numerator and denominator when the binary operand is first. A conservative
scale guard ensures that an exactly dyadic result is normal before the
exact packer runs. Subnormal, out-of-range and inexact candidates proceed
through the incumbent paths.

Ordinary mixed addition and subtraction still use the small-ratio
kernel when both ratios fit. The binary operand's odd significand is
computed once. Its scale must fit in the numerator or in the one-bit
denominator before either shift is performed. Wide mixed alignment
can still require BigInteger materialization.

## Exact packing

For a coprime odd pair `a/d` and scale `k`, let `ha` and `hd` be the
unused bits in the two rational fields. After considering exact binary
representation, the packer accepts a rational only if both capacities are
nonnegative and `[k-ha,k+hd]` intersects the legal exponent range. It
chooses the lowest exponent in that intersection. These optimized callers
establish coprimality before the packer separates powers of two. Production
results follow the same binary precedence and tie rules as the existing
encoders. [Numerical verification](VALIDATION.md)

## Separated addition and scaled remainder

The separated-addition path checks a conservative lower binade bound `L` for the dominant operand.
A rational point close enough to compete is at least `2^(L-1)` in
magnitude, so its scale is at least `L-58`. The two rational denominators
have at most 58 bits each, making the separation of distinct such points
greater than `2^(L-174)`. Near a normal dominant value, the two adjacent
binary binades have half-step quantum at least `2^(L-113)`. A rational
dominant point is either exactly binary or its distance from such a
boundary exceeds `2^(L-171)`. A minor operand smaller than
`2^(L-176)` therefore keeps the same nearest choice. With Binary,
the nonzero exact sum is separated from representable points and uses
the binary selector. The proof excludes the subnormal boundary.
An exponent-anchor check handles the ordinary rejected cases.

The remainder kernel removes powers of two from the fields and carries a separate scale.
For admitted cross products `A=a*d` and `C=b*c`, both bit-length sums
are at most 128, and the denominator product uses at most 116 bits.
The shared-denominator case cancels the denominator first. For a common
origin `min(k,l)`, compute the integer remainder of the exactly aligned
magnitudes, then restore the dividend sign. When `k<l` and the shifted
divisor exceeds 128 bits, its value exceeds the already bounded dividend.
For large positive shifts, each remainder and power is below the modulus.
Their full product fits 256 bits and its high word is below the divisor.
The established 256-by-128 kernel then gives the exact modular result.
Scale is restored before one final encoding. An out-of-width cross
product uses the original exact fraction implementation.
