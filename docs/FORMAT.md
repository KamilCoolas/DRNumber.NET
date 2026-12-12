# DRNumber.NET format and public API specification

This specification covers `DRNumber64` and `DRNumber128` in the
`DRNumber` namespace.
See [validation](VALIDATION.md) for source and wire compatibility checks.

## Representation

A DRNumber word contains a mode bit, a sign bit, and a payload, in that order
from the most significant bit. The sign bit is 0 for positive values.

| Type | Binary payload (exponent / fraction) | Binary exponent bias | Rational payload (exponent / numerator / denominator) |
| --- | ---: | ---: | ---: |
| `DRNumber64` | 11 / 51 bits | 1023 | 6 / 28 / 28 bits |
| `DRNumber128` | 15 / 111 bits | 16383 | 10 / 58 / 58 bits |

Binary mode has mode bit 0. Let `s` be the sign bit, `E` the stored
exponent, `f` the fraction field width, and `u` the unsigned fraction field.

- If `E = 0`, the value is `(-1)^s × u × 2^(1-bias-f)`.
- For a normal value, the value is `(-1)^s × (2^f + u) × 2^(E-bias-f)`.
- The all-ones exponent is reserved.

Rational mode has mode bit 1. The value is `(-1)^s × (p/q) × 2^j`,
where `j` is a signed two's-complement exponent and `p` and `q` are unsigned
numerator and denominator fields. The denominator must be nonzero.

| Limit | `DRNumber64` | `DRNumber128` |
| --- | --- | --- |
| Rational exponent range | −32 to 31 | −512 to 511 |
| Smallest positive value | `2^-1073` | `2^-16493` |
| Largest finite value | `2^1024 − 2^972` | `2^16384 − 2^16272` |

The all-zero word is canonical zero. Readers normalize binary signed zero
and rational words with zero numerator and nonzero denominator to that word.
Valid nonzero words from either mode can encode the same value. Equality,
ordering, and hashing use the numeric value.

## Rounding and exceptional cases

| Case | Contract |
| --- | --- |
| Default arithmetic and conversion into DRNumber | Preserve an exact representation when available. `Rounding.BestFraction` selects the representable value with the smallest absolute error across both modes, subject to the overflow rule below. |
| `Rounding.Binary` | Preserve an exact representation in either mode when available. Otherwise, round to the nearest binary value with ties to an even significand. |
| Equal errors in `BestFraction` | Resolve binary midpoints by even significand. Prefer a binary candidate over an equally close rational candidate. Between rational candidates, prefer the lower signed exponent, then the smaller magnitude. |
| Underflow | Subnormal values are representable. Any result rounded to zero uses canonical zero. Exact methods report a nonzero result that cannot be represented as inexact. |
| Overflow in arithmetic, encoding, or `Parse` | Throw `OverflowException` when binary rounding exceeds the finite exponent range. Exact `Try` methods return `false` and zero. |
| Division by zero, including `0/0` | Arithmetic and fraction construction throw `DivideByZeroException`, including exact variants. Fraction text with a zero denominator is invalid. |
| NaN or infinity as floating-point input | Throw `ArgumentOutOfRangeException`. `TryFromDoubleExact` returns `false`. |
| Square root of a negative value | Throw `ArithmeticException`. |
| Inexact result from `Try*Exact` or `*Exact` | The `Try` method returns `false` and zero. Its throwing arithmetic counterpart throws `InexactResultException`. |

See [validation](VALIDATION.md) for the independent rounding audit and exact
reference checks.

## Text

`Parse`, `TryParse`, and `TryParseExact` accept integers, decimals, scientific
notation using `e` or `E`, fractions with integer components, and hexadecimal
words prefixed by `0x` or `0X`. Hexadecimal words require exactly 16 digits for
`DRNumber64` or 32 for `DRNumber128`. Leading and trailing whitespace and
whitespace around the fraction slash are allowed. The format provider supplies
the decimal separator and signs, including the exponent sign. A null provider
uses the current culture. The grammar excludes group separators, currency
symbols, and percentages. Decimal text is interpreted as a fraction before
encoding.

`Parse` throws `FormatException` for invalid syntax, invalid raw words, and a
zero denominator. The `string` overload throws `ArgumentNullException` for
a null reference. The `TryParse` methods return `false` and zero for invalid
input and overflow. `TryParseExact` also rejects values that require rounding.

| Format | Output |
| --- | --- |
| `G` (default) | An integer or a reduced fraction with a positive denominator. Parsing the result preserves the value. |
| `R` | A culture-independent hexadecimal word with a `0x` prefix. Parsing preserves the bits of a valid nonzero value. |
| `F`, `F0`–`F99` | Fixed-point decimal text. Decimal midpoints round to an even final digit. Plain `F` uses the culture's default number of decimal places. |

Both `TryFormat` and `ToString` throw `FormatException` for unsupported
formats. A too-short destination makes `TryFormat` return `false` with zero
characters written and the buffer intact. The span implementation writes
raw hex and bounded general or fixed-point output directly. Larger
general and fixed-point output can allocate an intermediate string.
[Conversion and text implementation](CONVERSION-TEXT.md)

## Conversions

- Widening from `DRNumber64` to `DRNumber128` preserves the numeric value.
  Narrowing uses the default rounding policy. `TryFromDRNumber128Exact`
  requires exact representation.
- Conversion from `decimal`, `double`, `float`, and `Half` starts with
  the exact source value. For example, `0.1m` and `0.1d` represent different
  rationals. `TryFromDoubleExact` and `TryFromDecimalExact` require exact
  representation.
- Conversion to `Half`, `float`, and `double` rounds at the target
  precision with ties to even. Overflow can produce the target type's infinity.
  A negative value can underflow to the target type's negative zero.
- Conversion to `decimal` throws `OverflowException` outside its numeric
  range. Within range it selects the closest representable value across scales
  0–28. A tie within one scale goes to the even coefficient. Between scales,
  equal errors favor the coarser scale. `TryToDecimalExact` returns `false`
  if rounding would be required or the value is out of range.
- Conversion to `BigInteger` and the C# integer types truncates toward zero.
  Fixed-width types throw `OverflowException` when the truncated integer
  falls outside their range. `TryToInt64Exact` and `TryToUInt64Exact` require
  an integer in the target range.

## Serialization and compatibility

Binary serialization writes the word in big-endian byte order, exactly 8 or
16 bytes. `TryWriteBytes` writes only that prefix of a larger buffer. A shorter
buffer returns `false`. `TryReadBytes` requires the exact length and a valid
word. `FromBytes` and `FromBits` throw `ArgumentException` for invalid input.

| Value or case | `DRNumber64` word | `DRNumber128` word |
| --- | --- | --- |
| Canonical zero | `0000000000000000` | `00000000000000000000000000000000` |
| Legacy binary signed zero, read as zero | `4000000000000000` | `40000000000000000000000000000000` |
| One, binary mode | `1FF8000000000000` | `1FFF8000000000000000000000000000` |

The `System.Text.Json` converters write an `R` string for values and an `R`
property name for dictionary keys. On input they accept invariant-culture
text, number tokens interpreted from their original text, and legacy objects
with an integer `Bits` field. A duplicate `Bits` field, an invalid word, an
unsupported token, or overflow produces `JsonException`.

## Accumulation and statistics

`ExactAccumulator` sums stored operands exactly, including each product in
`AddProduct`. `ToFraction` returns a reduced fraction. `ToDRNumber64` and
`ToDRNumber128` round once under the requested policy. The narrow state uses
a 128-bit numerator and a 128-bit odd denominator with a separate dyadic
exponent. Larger states use a buffer of 64-bit limbs (`WideSum`) and can fall
back to `BigInteger`. `IsWide` reports promotion to wide storage. The point
of promotion is an implementation detail and preserves the exact value.

`Statistics128` and `Statistics64` interpret each operand as its exact stored
value and round once per output. `Statistics64` widens its input values
exactly before computing. `Mean` and the population statistics divide by
the sample count and require a nonempty input. The sample statistics divide
by count minus one and require at least two samples. Both covariance methods
require equal-length inputs.

`FitLine` performs ordinary least squares with an intercept. It requires two
equal-length spans with at least two samples and throws `ArithmeticException`
when the stored x values have zero variance. It returns the slope and fitted
value at the first x, rounded independently from their exact values.

The `Statistics128` variance implementation can use a certified interval
under `BestFraction`. After rounding all coordinates down on the same
dyadic grid, a pairwise difference has error less than one grid step.
For an integer grid difference `z`, the change in the squared difference
is bounded by `2|z| + 1` in squared grid units.
Summing these bounds over pairs brackets the variance. If both endpoints
round to the same `BestFraction` word, that word applies throughout the
interval. Otherwise the implementation evaluates exact moments.
`Rounding.Binary` uses exact moments because an exactly representable rational
inside the interval can affect the decision.

## Geometric predicates

`Predicates.Orient2D` and `InCircle` return the sign of the exact determinant
over the stored coordinates. `InCircle` uses a floating-point filter with
an error bound based on the determinant's permanent. An inconclusive filter
falls back to exact evaluation on a common denominator.
`SegmentsIntersect` tests closed segments, including collinear overlaps.

## Other numeric operations

`IsZero`, `IsNegative`, `IsPositive`, `Signum`, `Abs`, `Min`, `Max`,
`Clamp`, `IsInteger`, `TryGetFraction`, and `One` operate without rounding.
`Reciprocal()` evaluates `One / this` under `BestFraction` and throws
`DivideByZeroException` for zero.

`Floor`, `Ceiling`, `Truncate`, and `Round(MidpointRounding)` first select an
integer exactly. If that integer exceeds the precision of the format, the
result passes through the usual rounding policy. For example, a fraction
near `2^59` in `DRNumber64` can round to an integer that cannot be stored
exactly.

`Pow(value, int)` computes the power exactly before rounding once. The general
path throws `OverflowException` when its estimated bit count for the larger
operand exceeds `2^22`, or when final encoding overflows. A negative power
of zero throws `DivideByZeroException`.
