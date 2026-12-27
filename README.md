# DRNumber.NET

[![Product validation](https://github.com/KamilCoolas/DRNumber.NET/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/KamilCoolas/DRNumber.NET/actions/workflows/ci.yml)
[![MIT license](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/KamilCoolas/DRNumber.NET/blob/main/LICENSE)

Fixed-width binary–rational numbers for .NET. Store fractions exactly when representable, use a wide binary exponent range, and control rounding within immutable 8-byte and 16-byte values.

**[Open the interactive Playground](https://kamilcoolas.github.io/DRNumber.NET/#playground)**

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

All three operands of the sum fit exactly. Adding the first two with an ordinary operator rounds back to the large power of two. Subtraction then yields zero. `Sum` keeps the intermediate total as an exact rational, so cancellation leaves the stored third intact.

## Installation

The package ID is **DRNumber.NET**, the namespace is **DRNumber**, and the target framework is **net10.0**. Check the [NuGet version list](https://www.nuget.org/packages/DRNumber.NET#versions-body-tab). Use the command below only after 0.9.0-beta.4 is listed. To evaluate the local candidate before publication, follow the source build instructions.

```bash
dotnet add package DRNumber.NET --version 0.9.0-beta.4 --source https://api.nuget.org/v3/index.json
```

To build and try `0.9.0-beta.4` from source, run these Bash commands from the repository root with the SDK pinned in `global.json`.

```bash
dotnet pack src/DRNumber -c Release -o .artifacts/feed
dotnet new console -f net10.0 -o .artifacts/demo
dotnet add .artifacts/demo package DRNumber.NET --version 0.9.0-beta.4 --source "$PWD/.artifacts/feed"
```

Paste the opening example into `.artifacts/demo/Program.cs` and run `dotnet run --project .artifacts/demo --no-restore`. To run the included sample directly from source, use `dotnet run --project samples/Quickstart -c Release`.

## Resource-controlled operations

**New in beta.4** — Faster rounding for difficult exact totals and faster exact-only checks for large fractions. The API, binary and JSON formats and default rounding policy are unchanged.

**New in beta.3** — Set limits on UTF-8 or UTF-16 input with `TryParseBounded`. For streaming sums and paired statistics, use `ControlledExactAccumulator` or `ControlledExactMoments` to cap the number of items and the size of the exact state. If an update exceeds a limit, the batch reports how many items were accepted and the previous exact total remains available.

For example, with a 512-item limit on a batch of 1,024 values, you can read the exact total of the first 512 and resume at item 513. All 320 restrictive batches in our resource tests stopped at the expected prefix. All 40 active cancellation tests preserved the accepted prefix.

[Resource limits and C# examples](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/RESOURCE-LIMITS.md) · [Compatibility and release notes](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/BETA3-RELEASE.md)

### How much does a controlled sum cost?

**One million fractions with a shared denominator** took a median of **347 ms with DRNumber64** and **378 ms with DRNumber128**, with zero measured managed allocations during the updates. Changing denominators can make the exact state grow quickly, even in a much shorter stream.

| Controlled sum | DRNumber64 median / P95 | DRNumber128 median / P95 | Median managed bytes per batch, either width |
| --- | ---: | ---: | ---: |
| 1,024 shared denominator | 0.378 / 0.395 ms | 0.406 / 0.417 ms | 0 |
| 1,024 changing denominators | 15.712 / 15.773 ms | 15.755 / 15.791 ms | 1,845,448 |
| 1,000,000 shared denominator | 346.696 / 350.273 ms | 377.777 / 389.082 ms | 0 |

Each row uses 20 isolated runs per width on a Ryzen 7 9800X3D, Linux x64, .NET 10.0.16, pinned to one logical CPU. Timings cover updates only. Use the existing unrestricted accumulator for trusted streams when throughput matters most. Its median was 95 ms for the same million-item DRNumber64 sum. Cancellation is cooperative and structural limits cannot guarantee a memory ceiling or deadline.

Across six additional summation workloads, both widths returned the exact source result in five and met the normalized error tolerance of 10⁻¹² in all six. Arbitrary-precision rational controls returned all six exactly. [See workloads, comparisons and raw measurements](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/benchmarks/beta3/final/README.md).

## Applications and Playground

Run the six executable application examples covering engineering, invoices,
statistics, geometry, collection processing and scientific scaling. The
expanded benchmark panel measures Rationals and PeterO.Numbers ERational
directly alongside the existing controls.

[Applications and type selection](https://github.com/KamilCoolas/DRNumber.NET/blob/main/samples/Applications/README.md) ·
[Expanded benchmark evidence](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/benchmarks/applications/README.md) ·
[Build and run the local WebAssembly Playground](https://github.com/KamilCoolas/DRNumber.NET/blob/main/playground/README.md)

## Features

- Two immutable value types combine a binary significand and exponent or a scaled ratio in one word. Fractions such as 1/3 and 1/7 can be represented exactly.
- Both widths support explicit rounding, exact-or-fail arithmetic, Generic Math, exact-intermediate sums and dot products, reusable accumulators, paired statistics and geometric predicates.
- Both support numeric conversions, culture-aware parsing and formatting, character and UTF-8 spans, JSON and fixed-width binary serialization. The library supports trimming and Native AOT and has zero runtime NuGet dependencies.

## Choosing a numerical type

The ranges below describe positive magnitudes, from the least positive value to the exclusive upper power of two for binary formats. Precision includes the implicit leading bit in a normal binary value. IEEE binary128 here denotes the IEEE format implemented by the native benchmark control.

| Type | Stored size | Exact examples | Precision | Range | Special values |
| --- | ---: | --- | --- | --- | --- |
| double | 8 B | 1/8 | 53 binary bits | 2^-1074 to <2^1024 | Signed zero, NaN, infinities |
| decimal | 16 B | 1/8, 1/10 | 96-bit integer coefficient, scale 0–28 | 10^-28 to 2^96−1 inclusive | Signed zero encodings |
| DRNumber64 | 8 B | 1/8, 1/10, 1/3 | 52 binary bits or 28-bit numerator and denominator | 2^-1073 to <2^1024 | Canonical zero, finite |
| DRNumber128 | 16 B | 1/8, 1/10, 1/3 | 112 binary bits or 58-bit numerator and denominator | 2^-16493 to <2^16384 | Canonical zero, finite |
| IEEE binary128 | 16 B | 1/8 | 113 binary bits | 2^-16494 to <2^16384 | Signed zero, NaN, infinities |
| Arbitrary-precision rational | Variable | Any finite integer ratio within resources | Variable | Limited by resources | Depends on library |

| Type | Rounding and intermediate storage | Typical use |
| --- | --- | --- |
| double | Hardware binary rounding, normally nearest-even, fixed-size intermediates | High-throughput approximate arithmetic |
| decimal | Scaled decimal operations, rounded when scale or coefficient capacity is exhausted, bounded working precision | Decimal prices and quantities |
| DRNumber64 | Exact ingress when possible, selectable fallback, some operations allocate growing integers | Dense arrays of ratios with small fields |
| DRNumber128 | Same policies, wider fields and binary range, exact reductions may grow | Paired statistics or widely separated magnitudes |
| IEEE binary128 | Binary rounding, fixed precision, implementation-dependent software cost | Wide-range floating-point calculations |
| Arbitrary-precision rational | Rational operations remain exact as integers grow | Exact references or results that exceed fixed fields |

DRNumber rational scales span −32…31 and −512…511 respectively. The binary ranges in the table do not extend the rational fields. DRNumber uses its own wire format. [Format and exact bounds](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/FORMAT.md)

## Rounding and exactness

Both policies preserve an exactly representable result in either mode. Otherwise `Rounding.BestFraction` compares binary and scaled rational candidates and chooses the closest under the format's tie and overflow rules. `Rounding.Binary` falls back to the nearest binary value with ties to an even significand. Use `TryFromFractionExact` or `TryAddExact` to test representability. Throwing exact arithmetic reports an inexact result with `InexactResultException`.

```csharp
using System;
using DRNumber;

Console.WriteLine(DRNumber128.FromDecimal(0.1m)); // 1/10
Console.WriteLine(DRNumber128.FromDouble(0.1d));  // 3602879701896397/36028797018963968
```

Conversion starts from the exact source value. Later arithmetic sees the stored operands, including any earlier rounding. An exact intermediate prevents further loss inside a reduction. Its final encoding can still round because fixed-width storage cannot preserve every rational result exactly.

## Accuracy and performance

Eight methods evaluate twelve workloads from the same rational source records. Exactness uses rational equality. The tolerance is an absolute error divided by `max(1, abs(exact))` of at most 10^-12. Unsupported inputs count toward the twelve tasks and cannot pass either test.

<!-- panel-start -->
| Method | Inputs preserved / 436 | Exact / 12 | Within tolerance / 12 | Unsupported |
| --- | --- | --- | --- | --- |
| double | 121 | 1 | 8 | 1 |
| double + Neumaier | 121 | 2 | 9 | 1 |
| decimal | 123 | 1 | 11 | 1 |
| DRNumber64 | 338 | 8 | 9 | 1 |
| DRNumber128 | 436 | 10 | 12 | 0 |
| Native binary128 | 122 | 2 | 12 | 0 |
| Managed BigInteger rational | 436 | 12 | 12 | 0 |
| GMP rational | 436 | 12 | 12 | 0 |

Median time per numeric source-to-result task (ns).

| Task | double | double + Neumaier | decimal | DRNumber64 | DRNumber128 | Native binary128 | Managed BigInteger rational | GMP rational |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| decimal-invoice | 51.2 | 56.7 | 184.6 | 270.7 | 502.0 | 169.3 | 312.0 | 293.4 |
| shared-sum | 2,280.0 | 2,442.3 | 8,982.6 | 8,249.8 | 11,806.0 | 3,672.3 | 12,786.5 | 8,853.3 |
| dot | 2,605.4 | 2,413.2 | 13,534.8 | 17,540.8 | 24,365.6 | 5,242.6 | 20,873.9 | 14,342.8 |
| covariance | 1,531.3 | 1,529.1 | 7,667.1 | 428,284.1 | 21,216.5 | 3,818.8 | 32,623.0 | 13,920.2 |
<!-- panel-end -->

DRNumber64 preserved the exact shared-denominator sum and finished sooner than both arbitrary-precision methods in this run. On offset covariance it missed the tolerance and took longer than either. DRNumber128 returned the exact covariance. Decimal and native binary128 met the tolerance in less time.

Input preservation counts 436 slots, including 116 auxiliary zeros. The timing table reports median nanoseconds for converting numeric source records and calculating a result. Prepared arithmetic, dispersion, allocation traffic and retained operand sizes are reported separately. GMP computes the complete rational internally and returns low words to the timed caller. The accuracy audit separately extracts the complete result. The managed exact competitor is a custom BigInteger implementation. In this panel, Rationals 2.3.0 serves as a test reference. [Benchmark methods and CSV evidence](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/benchmarks/README.md)

### Beta.2 application benchmarks

The separate beta.2 panel directly benchmarks Rationals 2.3.0, PeterO.Numbers ERational 1.8.2 and GMP alongside the DRNumber types and other controls. It measures two sums on Linux x64 with .NET 10 and a Ryzen 7 9800X3D. The shared-denominator profile uses 64 operands and the changing-denominator profile uses 16. Both DRNumber types returned the exact shared sum, 2510/1009. They represented all 16 changing-denominator inputs exactly and rounded the final sum, whose exact denominator is 148 bits. Rationals, ERational and GMP returned both sums exactly. All ten methods met the normalized error tolerance of 10^-12 on both profiles.

| Method | Shared denominator (µs) | Changing denominators (µs) |
| --- | ---: | ---: |
| DRNumber64 | 6.940 | 91.311 |
| DRNumber128 | 10.305 | 21.835 |
| Rationals | 3.434 | 3.806 |
| ERational | 10.974 | 44.196 |
| GMP | 6.838 | 1.671 |

The table shows median source-to-result times, including operand conversion. Rationals was faster than both DRNumber types in both profiles. GMP and DRNumber64 had close medians on the shared sum. GMP was faster than both DRNumber types on changing denominators, and ERational was faster than DRNumber64 on that profile. The full results include prepared arithmetic timings, raw samples, dispersion and allocation data. [Application benchmark methods and results](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/benchmarks/applications/README.md)

A separate experiment used fresh processes and three repetitions per method and dataset to estimate retained managed heap after full garbage collection. For arrays of one million equivalent small-integer fractions, the measured deltas were about **8 MB** for DRNumber64, **16 MB** for DRNumber128, **32 MB** for Rationals and **79.86 MB** for ERational. These figures cover the populated arrays and their reachable values relative to a warmed baseline. The experiment ran no reductions, so it provides no estimate of arithmetic working memory. [Retained operand measurements](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/benchmarks/applications/retained-operands.csv)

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

An accumulator can merge partition totals and export a reduced fraction. A moments snapshot keeps both means, variances, covariance and fitted-line inputs available for repeated summaries. Each summary field rounds independently at its requested width.

## Generic Math and interoperability

```csharp
using System;
using System.Numerics;
using DRNumber;

static T Twice<T>(T value) where T : INumber<T> => value + value;
Console.WriteLine(Twice(DRNumber64.FromFraction(1, 7))); // 2/7
```

Use named constructors or Generic Math conversions for integer, decimal and binary floating-point sources. Parse integer, fraction, decimal, scientific or raw-word text. Format with `G` for a reduced fraction or integer, `F` for fixed-point text, or `R` for a round-trippable hexadecimal word. Binary interchange writes exactly 8 or 16 bytes in big-endian order. JSON converters write raw-word strings and accept supported text, number tokens and integer `Bits` objects. [Generic Math](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/GENERIC-MATH.md) · [Conversion and text](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/CONVERSION-TEXT.md)

## Limitations

DRNumber has no stored NaN, infinities or signed-zero distinction. Each width gives up one binary significand bit relative to its corresponding IEEE format. A rational result can exceed the numerator, denominator or exponent fields. Performance depends on operand shape and execution cost varies. Exact sums and paired statistics can accumulate large integers and denominators even when individual operands occupy only 8 or 16 bytes. Applications handling untrusted input should bound text length, exponent magnitude, batch size, execution time and working memory. [Resource limits](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/RESOURCE-LIMITS.md)

## Documentation, validation and contribution

[Documentation](https://github.com/KamilCoolas/DRNumber.NET/tree/main/docs) · [Examples](https://github.com/KamilCoolas/DRNumber.NET/tree/main/samples) · [Benchmarks](https://github.com/KamilCoolas/DRNumber.NET/tree/main/benchmarks) · [Numerical validation](https://github.com/KamilCoolas/DRNumber.NET/blob/main/docs/VALIDATION.md) · [Contributing](https://github.com/KamilCoolas/DRNumber.NET/blob/main/CONTRIBUTING.md) · [MIT license](https://github.com/KamilCoolas/DRNumber.NET/blob/main/LICENSE)
