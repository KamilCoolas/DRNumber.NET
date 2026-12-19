Set explicit limits on UTF-8 and UTF-16 parsing, accumulate exact sums and paired statistics within a chosen budget, and cancel work without losing the accepted prefix. Both number formats and all previous public signatures are preserved. The .NET 10 library has no runtime package dependencies.

On a Ryzen 7 9800X3D running Linux x64 and .NET 10.0.16, one million shared-denominator updates took 347 ms for DRNumber64 and 378 ms for DRNumber128 at the median of 20 runs, with zero measured managed allocations during updates. Changing denominators can increase both time and memory substantially. Limits are structural and cancellation is cooperative.

[Examples](https://github.com/KamilCoolas/DRNumber.NET/blob/v0.9.0-beta.3/docs/RESOURCE-LIMITS.md) · [Measurements and limitations](https://github.com/KamilCoolas/DRNumber.NET/blob/v0.9.0-beta.3/docs/benchmarks/beta3/final/README.md) · [NuGet versions](https://www.nuget.org/packages/DRNumber.NET)

SHA256SUMS covers the attached archives before NuGet repository signing.
