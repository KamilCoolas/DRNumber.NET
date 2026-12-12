# Conversion and text

| Entry point | Exact source used for encoding |
| --- | --- |
| `FromDouble`, `FromSingle`, `FromHalf` | The dyadic value stored in the floating-point source, including subnormals. For example, binary64 `0.1` denotes `3602879701896397/36028797018963968`. |
| `FromDecimal` | The signed 96-bit coefficient divided by ten to the stored scale. Decimal `0.1m` denotes `1/10`. |
| `FromFraction` | The exact integer quotient, with sign normalization and reduction before encoding. The overload accepting a rounding policy preserves exact encodings for either policy. |
| `Parse` | The exact rational described by the decimal, scientific or fraction lexeme. Raw hexadecimal input instead decodes and validates the stored word. |

Ordinary numeric ingress encodes the exact source once. The existing
exact-or-fail methods compare against that source and clear the output on
failure. Numeric zero is canonicalized. Raw input preserves valid alias
words. Finite overflow and invalid source behavior follow the existing
entry points.

## Fixed-width admission

Decimal bit extraction uses four stack integers. All decimal scales fit the
lazy powers-of-ten table, and both the 96-bit coefficient and the largest
decimal divisor, `10^28`, fit in `UInt128`. Fixed-width reduction feeds
the existing encoder. Its arithmetic search may still use arbitrary
precision. The reference mode and the outgoing exact decimal comparison
retain the original BigInteger decimal decomposition.

The long fraction path extracts unsigned magnitudes, recognizes an exact
dyadic by its power-of-two denominator, and tries the incumbent exact packer
after one reduction when the reduced fields fit the layout. The existing
BigInteger admission checks operand widths before narrowing. Native
128-bit integer ingress normalizes the sign with unsigned magnitude
arithmetic so it covers the signed minimum.

For DRNumber64, a finite binary64 word with a clear low bit is an exact
binary encoding. An odd word outside the possible rational envelope is an
exact midpoint between adjacent binary words. Rounding retains the even
word and handles carry through the exponent. Odd words inside the envelope
continue through the exact fraction encoder, which can select a closer
rational result. DRNumber128 already encodes finite binary64 directly.

## Text and interchange

Decimal and scientific parsing scan the established culture-sensitive
grammar. Short tokens use at most 128 stack characters. After dropping
insignificant zeros, up to 19 significant digits with effective decimal
shift from −18 through 18 fit the compact coefficient path. The parser
passes exact integers to the incumbent encoder. BigInteger construction
can allocate when those integers exceed its inline range. Longer tokens,
larger scales and slash fractions retain arbitrary-precision parsing and the
previous grammar and limits, including the existing exponent bound.

Character `TryFormat` writes raw uppercase `R` hex directly, with the
`0x` prefix. For `G` and `F`, it separates the stored scale and only
expands fields that fit in 128 bits. The fixed formatter uses the exact
quotient and remainder to round ties to even. Sign, decimal separator and
precision follow the provider. The bounded path uses two 39-character
digit buffers and checks total length before the first write. Wider
values, products beyond the word and fixed precision above 38 use the
original formatter. Both paths support the existing `F0`–`F99` contract.
The string-returning raw formatter retains its existing implementation.

The built-in JSON converters read short contiguous number tokens into a
128-character stack buffer. JSON strings and property names use the
reader's escape handling and UTF-8 validation. Segmented and larger tokens
use the incumbent string path. JSON values and dictionary keys write the
stored word as UTF-8 hex from a bounded stack buffer. Legacy object input
continues using the consumer's numeric JSON metadata. The existing
8-byte and 16-byte binary APIs still read and write big-endian raw words.
