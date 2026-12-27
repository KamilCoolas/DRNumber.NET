# Practical applications of DRNumber.NET

These synthetic examples test a choice of representation against an independent fraction calculation. They illustrate problems you can reproduce locally. The [application notes](../../samples/Applications/README.md) include the additional NIST dataset and its provenance. Run commands from the repository root with the pinned .NET 10 SDK.

## Convert a fractional dimension

A part is 7/3 inches long. Rounding the length before converting units introduces an avoidable error. DRNumber64 (DR64) stores both the length and the factor 127/5 exactly. The result is **889/15 mm**. The calculation preserves the stated dimension. Physical measurement uncertainty still applies.

[Engineering source](../../samples/Applications/Engineering/Engineering.cs) · `dotnet run --project samples/Applications -c Release -- Engineering`

## Split five cents three ways

Three charges each cover one third of a unit priced at five cents. DR64 retains the unsettled amount of 1/60 per line. Rounding each line to cents produces six cents. Here the invoice settles once, with ties to even. Give everyone one cent and distribute the remaining two in input order. The result is **2, 2, 1 cents**. A different contract may require a different allocation. Store settled amounts in integral cents.

[Finance source](../../samples/Applications/Finance/Finance.cs) · `dotnet run --project samples/Applications -c Release -- Finance`

## Check a batch before accepting its total

For 64 readings, let the numerator cycle from −5 to 5. The repeated profile cycles through seven odd denominators starting at 3. The mixed profile alternates 256 and 1009. Both DR64 and DRNumber128 (DR128) store every input and both totals exactly.

```csharp
using System;
using DRNumber;

var readings = new DRNumber64[64];
for (int i = 0; i < readings.Length; i++)
    if (!DRNumber64.TryFromFractionExact(i % 11 - 5, 3 + 2 * (i % 7), out readings[i]))
        throw new ArithmeticException();
if (!DRNumber64.TrySumExact(readings, out var total)) throw new ArithmeticException();
Console.WriteLine(total); // -3533/3003
```

Expect `repeated-64 = -3533/3003` and `mixed-64 = -1329/64576`. The [application](../../samples/Applications/DataProcessing/DataProcessing.cs) independently adds the source terms with [reduced BigInteger fractions](../../samples/Applications/Fraction.cs). A growing pool of distinct denominators can make final encoding inexact. Export the accumulator with `ToFraction()` if you need the full result.

`dotnet run --project samples/Applications -c Release -- DataProcessing`

## Recover a small signal around a large offset

For 32 pairs with `x = 4,000,000,000 + i/1009` and `y = 2x − 11`, a difference of large rounded moments can overwhelm the variance. DR128 preserves these inputs. The example checks the population variance **341/4072324**, twice that value for covariance and a fitted slope of **2** against centered rational data. DR64 loses precision on input. Exact accumulation cannot reconstruct the original coordinates.

[Statistics source](../../samples/Applications/Statistics/Statistics.cs) · `dotnet run --project samples/Applications -c Release -- Statistics`

## Classify nearly collinear points

A tiny change in one coordinate can flip the sign of a determinant. In the offset fixture, DR128 retains the source orientation **+1**. DR64 and `double` store a collinear triple and return **0** on those stored points. Verify coordinates at ingestion if the source classification matters.

[Geometry source](../../samples/Applications/Geometry/Geometry.cs) · `dotnet run --project samples/Applications -c Release -- Geometry`

## Size a large array

For a million values on a 1/1009 grid the payload is **8,000,000 bytes** with DR64 and **16,000,000 bytes** with DR128. The application compares exact sums and dot products against integer ticks and checks merged partitions. Array headers, temporary state and other arrays add to the process footprint. If the grid never changes, checked ticks may suffice.

[Data processing source](../../samples/Applications/DataProcessing/DataProcessing.cs) · `dotnet run --project samples/Applications -c Release -- DataProcessing --scale`

## Keep the remainder after cancellation

All three terms of 2⁹⁰⁰ + 1/3 − 2⁹⁰⁰ fit DR128. The first addition rounds away the third, leaving **0** after subtraction. `DRNumber128.Sum` keeps the intermediate total exact and returns **1/3**. Even this reduction can round if the final value exceeds the available fields.

[Scientific computing source](../../samples/Applications/ScientificComputing/ScientificComputing.cs) · `dotnet run --project samples/Applications -c Release -- ScientificComputing`

[Choose a type](../choosing-a-number/README.md) · [Read the evidence](../benchmarks/beta4/README.md) · [Try the Playground](https://kamilcoolas.github.io/DRNumber.NET/#playground)
