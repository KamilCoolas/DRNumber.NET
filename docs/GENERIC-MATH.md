# Generic Math

DRNumber64 and DRNumber128 implement `INumberBase<T>`, `INumber<T>`,
`ISignedNumber<T>` and `IMinMaxValue<T>`. Both have radix 2, one zero
encoding, symmetric finite bounds and numerical comparison across aliases.
A constrained caller can use arithmetic and span text interchange directly.

```csharp
static T Remainder<T>(ReadOnlySpan<byte> dividend, decimal divisor)
    where T : INumber<T> =>
    T.Parse(dividend, CultureInfo.InvariantCulture) % T.CreateChecked(divisor);
```

## Conversion policies

Integral sources such as `int` and `BigInteger` wrap to a narrower
integer under `CreateTruncating`. `decimal` and `double` sources clamp in
that case, after removing any fractional part toward zero. For example,
`byte.CreateTruncating(384)` yields 128 and
`byte.CreateTruncating(384.75m)` yields 255. `byte.CreateChecked(-0.75m)`
yields 0. IEEE destinations can produce infinity in all three modes.
The tables below apply the corresponding finite fractional-source rules to DRNumber.
[.NET runtime `INumberBase<T>`](https://github.com/dotnet/runtime/blob/v10.0.16/src/libraries/System.Private.CoreLib/src/System/Numerics/INumberBase.cs)

| Source → DRNumber | Checked | Saturating | Truncating |
| --- | --- | --- | --- |
| Same width | Preserve the raw word | Preserve the raw word | Preserve the raw word |
| Finite and in range | Existing ingress, nearest under BestFraction when inexact | Same | Same |
| Finite and outside the exact range | `OverflowException` | Clamp to signed finite bound | Clamp to signed finite bound |
| Signed infinity | `OverflowException` | Clamp to signed finite bound | Clamp to signed finite bound |
| NaN | `OverflowException` | Zero | Zero |

In-range underflow uses existing nearest rounding, including zero.
The source is interpreted exactly as an integer, a decimal, or its stored
binary floating value. Checked conversion permits finite inexact rounding.
Use the existing exact-or-fail APIs when exact representability is required.

| DRNumber → destination | Checked | Saturating | Truncating |
| --- | --- | --- | --- |
| Bounded integers | Truncate exact fraction toward zero, then check bounds | Truncate toward zero, then clamp | Truncate toward zero, then clamp |
| `BigInteger` | Truncate toward zero | Same | Same |
| `decimal` | Existing nearest-even conversion with range check | Same within range, otherwise clamp | Same within range, otherwise clamp |
| `Half`, `float`, `double`, `NFloat` | Existing nearest-even binary conversion, including signed underflow or infinity | Same | Same |
| Other DRNumber width | Follow its ingress rules | Same | Same |

Supported integer types include `char`, both native-sized integers and both
128-bit integers. Unknown types can participate via their own conversion hook.
If neither hook supports the pair, `Create*` throws `NotSupportedException`.
The original named constructors and casts retain their contracts, including
the original exception for nonfinite `FromDouble` and the existing arithmetic
overflow threshold.

## Classification and ordering

- Every valid word represents a finite real number. Zero is finite, canonical,
  even and positive under the Generic Math sign-bit predicate. The existing
  instance `IsPositive` remains strict numerical positivity.
- A nonzero binary value with exponent field zero is subnormal. Other nonzero
  binary values and all nonzero rational values are normal. Integer and parity
  predicates inspect the exact mathematical value.
- `IsCanonical` checks the stored word against the existing exact encoder
  for rational words, including dyadic aliases. All valid binary words are
  canonical. Equal values retain the left operand in the selectors.
- Equal magnitudes of opposite sign pick the positive value for
  `MaxMagnitude` and the negative value for `MinMagnitude`. The
  `Number` variants have the same ordering for this finite-only format.
- `CopySign` preserves nonzero magnitude bits and canonicalizes zero.
  Increment and decrement use the existing addition and subtraction with one.

## Exact-intermediate remainder

For stored fractions `x = a/b` and `y = c/d`, the result before rounding is
`(a*d % (b*c))/(b*d)`. The integer remainder has the sign of its dividend and
implements a quotient truncated toward zero. The library then rounds that one
fraction exactly once and encodes the result canonically. A zero divisor throws
`DivideByZeroException`. Operator `%` uses BestFraction.
`Remainder(x, y, rounding)` also exposes Binary, which preserves exact
representations before applying the binary-grid fallback.

## Styled text and UTF-8

The style-aware overloads accept any combination of leading/trailing whitespace,
leading/trailing sign, a decimal separator, group separators and a decimal
exponent. The provider defines the separators and signs. Group separators are
accepted in the integral part after at least one digit. Currency, parentheses,
hex and binary style flags throw `ArgumentException`, including in
`TryParse`. Explicit styles use decimal numeric syntax.

The overloads without styles accept the existing decimal, signed fraction and
fixed-width raw-hex grammar. This includes public UTF-8 `Parse`, `TryParse`
and `TryParseExact`. UTF-8 decoding is strict. Malformed input reports
`FormatException` from `Parse` or returns `false` and zero from
`TryParse`. Out-of-range input follows the character parser's overflow
behavior.

UTF-8 `TryFormat` supports the same `G`, `F` and `R` formats and providers
as character spans. `R` preserves raw aliases in the fixed-width hex syntax used
by JSON. A short destination returns `false`, writes zero bytes and leaves
the span untouched. Short inputs and compact outputs use stack scratch space.
Long input or general formatting may allocate.
