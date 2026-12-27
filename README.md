# DRNumber.NET

[![Product validation](https://github.com/KamilCoolas/DRNumber.NET/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/KamilCoolas/DRNumber.NET/actions/workflows/ci.yml)
[![MIT license](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/KamilCoolas/DRNumber.NET/blob/main/LICENSE)

Fixed-size numbers for .NET with exact fractions, a wide binary range and exact accumulation. Store each value in 8 or 16 bytes, keep representable fractions such as 1/3 and 1/7 exact, and round once when you sum.

[Interactive Playground](https://kamilcoolas.github.io/DRNumber.NET/#playground) · [Choose a type](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/choosing-a-number/README.md) · [Practical guide](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/use-cases/README.md) · [Six runnable applications](https://github.com/KamilCoolas/DRNumber.NET/blob/main/samples/Applications/README.md) · [Performance and accuracy](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/benchmarks/beta4/README.md)

```csharp
using System;
using System.Numerics;
using DRNumber;

var third = DRNumber64.FromFraction(1, 3);
Console.WriteLine(third + DRNumber64.FromDecimal(0.125m)); // 11/24

var large = DRNumber128.FromBigInteger(BigInteger.One << 900);
var fraction = DRNumber128.FromFraction(1, 3);
Console.WriteLine((large + fraction) - large);             // 0
Console.WriteLine(DRNumber128.Sum([large, fraction, -large])); // 1/3
```

All three terms fit. The first addition rounds back to 2⁹⁰⁰, so subtracting it leaves zero. `Sum` keeps the exact intermediate total until the final encoding.

## Install

Target **.NET 10**. The [DRNumber.NET package](https://www.nuget.org/packages/DRNumber.NET#versions-body-tab) uses the `DRNumber` namespace, supports Native AOT and has no runtime NuGet dependencies. [MIT license](https://github.com/KamilCoolas/DRNumber.NET/blob/main/LICENSE).

```bash
dotnet add package DRNumber.NET --version 0.9.0-beta.4 --source https://api.nuget.org/v3/index.json
```

For a source build, use the SDK from [global.json](https://github.com/KamilCoolas/DRNumber.NET/blob/main/global.json) and run `dotnet build DRNumber.NET.slnx -c Release`. Try `dotnet run --project samples/Applications -c Release -- Engineering DataProcessing`. The [browser demo](https://github.com/KamilCoolas/DRNumber.NET/blob/main/playground/README.md) has its own deployment schedule.

## When to use DRNumber

- Convert 7/3 inches to exactly 889/15 mm and decide how to display the result later.
- Carry thirds through an invoice calculation before applying a settlement rule.
- Keep a small signal when large terms cancel, or reuse one exact snapshot for means, covariance and a fitted line.

## Which type should I choose?

| | DRNumber64 (DR64) | DRNumber128 (DR128) |
| --- | --- | --- |
| Per array element | 8 bytes | 16 bytes |
| Binary precision | 52 bits | 112 bits |
| Scaled fraction | 28 bits per field | 58 bits per field |
| Start here for | Dense arrays of small ratios | Large offsets, wider ratios and statistics |

Each immutable value uses either binary or scaled rational storage. Both policies keep exact fractions that fit. Otherwise `Rounding.BestFraction` (default) compares binary and rational candidates. `Rounding.Binary` falls back to the binary grid with ties to even. [Format and bounds](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/FORMAT.md) · [Rounding rules](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/WIDE-ROUNDING.md)

## Accuracy, speed and memory

Check the source first. A binary floating-point literal can carry a different value from the decimal you intended.

```csharp
using System;
using DRNumber;

Console.WriteLine(DRNumber128.FromDecimal(0.1m)); // 1/10
Console.WriteLine(DRNumber128.FromDouble(0.1d));  // 3602879701896397/36028797018963968
```

Use `TryFromFractionExact` on input and `TrySumExact` on output when rounding is unacceptable. A reduction is exact over **stored operands**. Its final encoding can round. The array size excludes temporary integers and exact state, which can grow rapidly with distinct denominators.

## What changed in beta.4

A shorter search checks candidate fractions against the full integers. Large exact-only probes skip unnecessary work. The public API, rounding rules, JSON and wire formats remain unchanged.

On one Linux x64 Ryzen 7 9800X3D running .NET 10.0.16, warmed 16- and 64-term changing-denominator sums were **10.36× and 3.91× faster for DR64** than beta.3. DR128 achieved **1.21× and 1.23×**, below the 1.3× goal. These full tasks include loading and final rounding. All four totals required rounding. We selected this warmup after observing JIT transitions. Short jobs and other inputs can behave differently.

[Protocol and limitations](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/benchmarks/beta4/README.md) · [Paired intervals](https://github.com/KamilCoolas/DRNumber.NET/blob/main/benchmarks/CompetitiveSuite/v3/data/steady/pairs.csv) · [Raw samples](https://github.com/KamilCoolas/DRNumber.NET/tree/main/benchmarks/CompetitiveSuite/v3/data/steady) · [Division review](https://github.com/KamilCoolas/DRNumber.NET/blob/main/benchmarks/CompetitiveSuite/beta4-review/README.md)

## When another type is a better fit

Use `double` for hardware throughput, NaN or infinities. Use `decimal` for bounded decimal quantities or checked integer ticks for a fixed grid. Choose arbitrary-precision rationals when a growing denominator must survive every step. Rationals and GMP finished some [changing-denominator tasks](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/benchmarks/beta4/README.md) faster and retained the full result.

## Exact reductions and statistics

```csharp
using System;
using DRNumber;

DRNumber64[] x = [DRNumber64.FromFraction(1, 3), DRNumber64.FromFraction(2, 3)];
DRNumber64[] y = [DRNumber64.FromInt64(3), DRNumber64.FromInt64(6)];
Console.WriteLine(DRNumber64.Sum(x));                  // 1
Console.WriteLine(DRNumber64.DotProduct(x, y));        // 5

var total = new ExactAccumulator();
total.AddProducts(x, y);
Console.WriteLine(total.ToFraction());                 // (5, 1)

var moments = new ExactMoments();
moments.AddRange(x, y);
Console.WriteLine(moments.Snapshot().ToStatistics128().MeanX); // 1/2
Console.WriteLine(Statistics64.Summarize(x, y).MeanY);         // 9/2
```

Export a reduced fraction from an accumulator or merge partitions. Each field of a statistics summary rounds independently. For untrusted inputs, [bound parsing, exact state and batch sizes](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/RESOURCE-LIMITS.md) with `TryParseBounded`, `ControlledExactAccumulator` and `ControlledExactMoments`. Cancellation is cooperative. Set separate process memory and time limits.

## Generic Math and interoperability

```csharp
using System;
using System.Numerics;
using DRNumber;

static T Twice<T>(T value) where T : INumber<T> => value + value;
Console.WriteLine(Twice(DRNumber64.FromFraction(1, 7))); // 2/7
```

Use [Generic Math](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/GENERIC-MATH.md), UTF-8 spans and [text conversions](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/CONVERSION-TEXT.md). System.Text.Json converters write raw-word strings. Binary interchange uses 8 or 16 bytes in big-endian order. Both widths are finite with one canonical zero.

## Explore further

[Resource measurements](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/benchmarks/beta3/final/README.md) · [Beta.3 compatibility](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/BETA3-RELEASE.md) · [Application benchmarks](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/benchmarks/applications/README.md) · [Retained memory](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/benchmarks/applications/retained-operands.csv) · [Original panel](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/benchmarks/README.md)

[Documentation](https://github.com/KamilCoolas/DRNumber.NET/tree/main/docs) · [Examples](https://github.com/KamilCoolas/DRNumber.NET/tree/main/samples) · [Benchmarks](https://github.com/KamilCoolas/DRNumber.NET/tree/main/benchmarks) · [Numerical validation](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/VALIDATION.md) · [Contributing](https://github.com/KamilCoolas/DRNumber.NET/blob/main/CONTRIBUTING.md) · [MIT license](https://github.com/KamilCoolas/DRNumber.NET/blob/main/LICENSE)
