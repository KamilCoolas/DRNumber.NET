DRNumber64 and DRNumber128 store exact fractions when they fit and keep intermediate sums exact. This .NET 10 prerelease shortens the search for the nearest representable fraction, checks its candidates against the full integers and keeps the existing fallback. The public API, binary and JSON formats, rounding, budgets and cancellation behavior are unchanged. The library has no runtime NuGet dependencies.

```csharp
using System;
using System.Numerics;
using DRNumber;

var large = DRNumber128.FromBigInteger(BigInteger.One << 900);
var third = DRNumber128.FromFraction(1, 3);
Console.WriteLine(DRNumber128.Sum([large, third, -large])); // 1/3
```

On one Linux x64 Ryzen 7 9800X3D with .NET 10.0.16, warmed full sums of 16 and 64 changing-denominator terms improved **10.36× and 3.91× for DRNumber64** over beta.3. DRNumber128 improved **1.21× and 1.23×**, below the 1.3× goal. The three paired launches per case used two logical CPUs after extra warmup selected following observed JIT transitions. All four totals required rounding. A growing denominator can favor an arbitrary-precision library in both speed and accuracy.

## New guides and examples

[Choose a numeric type](https://github.com/KamilCoolas/DRNumber.NET/blob/v0.9.0-beta.4/docs/choosing-a-number/README.md) · [Practical applications](https://github.com/KamilCoolas/DRNumber.NET/blob/v0.9.0-beta.4/docs/use-cases/README.md) · [Performance, accuracy and memory](https://github.com/KamilCoolas/DRNumber.NET/blob/v0.9.0-beta.4/docs/benchmarks/beta4/README.md) · [Run the examples](https://github.com/KamilCoolas/DRNumber.NET/blob/v0.9.0-beta.4/samples/Applications/README.md)

The [division review](https://github.com/KamilCoolas/DRNumber.NET/blob/v0.9.0-beta.4/benchmarks/CompetitiveSuite/beta4-review/README.md) separates startup from warmed performance. The attached SHA256SUMS covers the archives before repository signing. [NuGet version history](https://www.nuget.org/packages/DRNumber.NET#versions-body-tab) tracks separate package availability.
