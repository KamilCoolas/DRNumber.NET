# Choosing a numeric type in .NET

Start with the quantity you must preserve. A counter, a decimal price and a gear ratio can all display as “0.33” while requiring different arithmetic.

- **Known grid** such as ticks or settled cents? Use a checked integer with an explicit scale if bounds are proven. Use `decimal` when decimal places matter and the coefficient fits.
- **Approximate measurements** with a tested error budget? Start with `double` and a stable algorithm.
- **Dense arrays of small fractions** such as 1/3 and 1/7? Test DRNumber64 (DR64). For larger ratios, wider shifts or small variations around a large offset, test DRNumber128 (DR128) at ingestion.
- **Every intermediate fraction must remain available exactly**, regardless of field width? Consider Rationals, PeterO.Numbers ERational or GMP. If only a reduction needs that property, a DR exact accumulator may suffice.

## What fits in an element?

Positive magnitudes below use the binary range for DR values. A rational also needs a legal scale and two fields that fit. See the [bit layouts](../FORMAT.md), [operand measurements](../benchmarks/applications/retained-operands.csv) and [scale experiment](../../benchmarks/CompetitiveSuite/v3/data/scale.csv). Sizes for external libraries refer to the tested x64 implementations.

| Type | Array slot | Additional operand storage | 1/3 and 1/7 exact? | Range or constraint |
| --- | ---: | --- | --- | --- |
| `double` | 8 B | None | No | 2⁻¹⁰⁷⁴ to below 2¹⁰²⁴ for positive finite values |
| `decimal` | 16 B | None | No | 96-bit coefficient, scale 0–28 |
| Scaled `long` | 8 B | Shared scale | Both if the scale is divisible by 21 | Signed 64-bit ticks divided by scale |
| DR64 | 8 B | None | Yes | 2⁻¹⁰⁷³ to below 2¹⁰²⁴, 28-bit ratio fields, scale −32…31 |
| DR128 | 16 B | None | Yes | 2⁻¹⁶⁴⁹³ to below 2¹⁶³⁸⁴, 58-bit ratio fields, scale −512…511 |
| Rationals 2.3.0 | 32 B | Large integer limbs | Yes | Grows with integers |
| ERational 1.8.2 | 8 B reference | Objects and integer storage | Yes | Grows with integers |
| GMP rational | Native struct | Native limb buffers | Yes | Grows with integers |

## What does the computation require?

| Type | Arithmetic and normalization | Cost to check |
| --- | --- | --- |
| `double` | Hardware rounding. Use shifted or compensated algorithms when appropriate. | Cancellation, input conversion, nonfinite values |
| `decimal` | Scale alignment and bounded decimal rounding | Division and loss of scale |
| Scaled integers | Specify rounding on rescaling and track squared scales in products | Checked overflow, wider intermediates |
| DR64 / DR128 | Exact when representable. Both select a canonical word. Reductions can maintain growing integers. | Rounding search, denominator growth and allocations |
| Rationals | Exact ratio. Request `CanonicalForm` for reduced output. | Intermediate growth and GCD |
| ERational | Exact finite ratio. `ToLowestTerms()` is a separate operation. | Object traffic and reduction frequency |
| GMP | Canonical rational arithmetic with native dependencies | Setup, limb storage, release and complete export |

In the [same diagnostic panel](../benchmarks/beta4/README.md), repeating small denominators favored DR64 over Rationals. Changing denominators reversed that ordering and only the flexible rational returned the entire fraction of those two methods. Check your required output before comparing costs.

## Four points where precision matters

1. **Source** — `0.1m` means exactly one tenth. `0.1d` already denotes a different fraction.
2. **Stored operand** — use `TryFromFractionExact(n, d, out var value)` to reject input rounding. `Rounding.Binary` preserves an exact rational such as 1/3. When no exact representation fits, it rounds on the binary grid. The default `BestFraction` also considers scaled ratios under the [rounding rules](../WIDE-ROUNDING.md).
3. **Exact state** — `Sum` and `DotProduct` avoid intermediate rounding of stored inputs. For streaming updates, `ExactAccumulator.AddRange` and `ToFraction()` expose the reduced total. State and temporary memory may grow far beyond the array.
4. **Returned word** — `TrySumExact(values, out var sum)` and `TryDotProductExact(x, y, out var dot)` test whether that total fits. Use the same width for the inputs and the static method. On failure, export the state, widen the calculation or explicitly accept rounding.

```csharp
using System;
using DRNumber;

DRNumber64[] values = [DRNumber64.FromFraction(1, 3, Rounding.Binary),
                       DRNumber64.FromFraction(1, 7)];
if (!DRNumber64.TrySumExact(values, out var sum)) throw new ArithmeticException();
Console.WriteLine(sum); // 10/21
var state = new ExactAccumulator();
state.AddRange(values);
Console.WriteLine(state.ToFraction()); // (10, 21)
```

| Common surprise | What to do |
| --- | --- |
| `FromDouble(0.1)` differs from `FromDecimal(0.1m)` | Preserve the source format until conversion. |
| `1 / 3` gives zero in C# | Call `FromFraction(1, 3)` before division. |
| An addition loop loses a small remainder | Use `Sum` and test the final encoding. |
| Rounded invoice lines disagree with the total | Define when to settle and who receives any remaining cents. |
| Small inputs create a huge denominator | Bound stream length and state with [controlled operations](../RESOURCE-LIMITS.md). |

[Run six applications](../use-cases/README.md) · [Compare measurements](../benchmarks/beta4/README.md) · [API](../API.md)
