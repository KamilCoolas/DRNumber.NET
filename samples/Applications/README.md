# Practical DRNumber.NET applications

[Choosing a numeric type](../../docs/choosing-a-number/README.md) · [Practical applications](../../docs/use-cases/README.md) · [Performance, accuracy and memory](../../docs/benchmarks/beta4/README.md)

Run `dotnet run --project samples/Applications -c Release -- DataProcessing` to check repeated-64 and mixed-64 against independent fractions in both widths.

Run all six applications from the repository root with the SDK pinned by `global.json`.

```sh
dotnet run --project samples/Applications -c Release
dotnet run --project samples/Applications -c Release -- Engineering Finance
dotnet run --project samples/Applications -c Release -- DataProcessing --scale
```

Every example reports a reference expressed as a reduced integer fraction, errors and local diagnostic timings. The examples calculate true relative error against nonzero references and normalized error against `max(1, abs(reference))`. The timer reports average latency and current-thread managed allocation after a first calculation. Use [the competitive evidence](../../docs/benchmarks/applications/README.md) for controlled BenchmarkDotNet comparisons.

| Domain | Input and reference | Numerical choice |
| --- | --- | --- |
| [Engineering](Engineering/Engineering.cs) | Convert 7/3 inches using the exact factor 127/5 mm. Other examples use 231 cubic inches per US liquid gallon, a synthetic 19:73 gear pair and a simulated measurement. The reference multiplies or divides exact fractions. | DR64 preserves small ratios and their unit factors compactly. Double suits many measured quantities within known error tolerances. Decimal preserves the supplied decimal reading here. Exact arithmetic preserves the input semantics of a measurement. [NIST Handbook 44, Appendix C](https://doi.org/10.6028/NIST.HB.44-2026) |
| [Finance](Finance/Finance.cs) | A synthetic invoice has three 1/3-unit charges at five cents per unit. Independent rounding gives six cents. Settlement of the total gives five cents and allocates 2, 2 and 1 cent. The contract uses integer cents and midpoint-to-even. | Preserve fractions through the specified settlement step. Decimal suits decimal prices. Checked integral cents suit amounts that have already been settled. |
| [Statistics](Statistics/Statistics.cs) | A synthetic offset series has 32 pairs with denominator 1009 and a known affine response. Independent two-pass centered rational moments supply mean, variance, covariance and fitted values. The public NIST PiDigits dataset supplies a second univariate check. | Shifted Double and Decimal formulas limit cancellation. DR128 preserves this offset fixture and supports repeated queries from a shared exact snapshot. DR64 rounds many source coordinates. Reordering the same pairs preserves slope and moments. The fitted value uses the first x of the resulting stream. |
| [Geometry](Geometry/Geometry.cs) | Deterministic near-collinear, near-cocircular and proper crossing fixtures. The reference evaluates exact rational determinants. The binary64 filter uses conservative first-stage error bounds and an exact rational fallback on stored values. [Shewchuk’s adaptive predicates](https://www.cs.cmu.edu/~quake/robust.html) | Preserve coordinates before asking for exact classification. In the offset case Double and DR64 store collinear points, while DR128 retains the positive orientation of the source. |
| [Data processing](DataProcessing/DataProcessing.cs) | Shared denominator 1009, distinct-denominator growth, and cancellation of opposite powers of two. Exact integer ticks independently verify shared-grid sums and products. Other fixtures use reduced fractions. | Fixed-width arrays suit dense storage. Exact reductions avoid order-dependent intermediate rounding. Arbitrary-precision export preserves a total whose denominator outgrows either fixed representation. |
| [Scientific computing](ScientificComputing/ScientificComputing.cs) | The witnesses use powers of two derived from integers, exact rational scaling and wide-range cancellation. | DR128 can store 2^1100 and (1/7) × 2^568 exactly. The next positive-scale witness for 1/7 rounds. EFloat with the binary128 context offers a conventional wide binary grid. ERational provides an exact reference. |

## Dataset provenance

- **NIST StRD PiDigits**, source [data and certified values](https://www.itl.nist.gov/div898/strd/univ/data/PiDigits.dat), retrieved 2026-12-12. The source has no version identifier. The original SHA-256 is `e9421a2f4c0a31c505099332b4d22e507e808953c3c57bddae9226f25587d7d2`. The repository redistributes the digits of the mathematical constant, which are public-domain mathematical facts. It omits the surrounding publication copy. Preprocessing skips the 60-line header, strips ASCII whitespace on each data line and concatenates the 5,000 digits followed by a single LF. The derived SHA-256 is `6a2aec7552f2aaa76c88298aaa773096ea7d517fc932892592d4d8ad3d1bd8d5`. The series was constructed as a numerical test. The exact mean is 11337/2500 and sample variance is 51374931/6248750.
- The engineering quantities use documented unit definitions. The simulated sensor reading, gear pair, invoice, offset series, geometry and collection workloads are reproducible fixtures generated by the C# sources.

To validate all six examples against the exact local release package, run
`python3 scripts/check.py smoke` from the repository root. This restores DRNumber.NET
from the isolated build feed and obtains the two application-only comparators from NuGet.

## Choosing a type

- **Double** for high throughput with a quantified tolerance, or stable approximate methods such as shifted two-pass statistics and compensated sums.
- **Decimal** for base-ten quantities within its precision and range, with explicit settlement or presentation rounding.
- **DRNumber64** when small exact ratios fit and dense 8-byte storage matters.
- **DRNumber128** for wider exponent or rational fields, or when source preservation and the final encoding need more headroom.
- **Rationals** for managed exact fractions beyond the fixed-width envelopes. It was faster than both DR widths in the two measured summation profiles.
- **ERational** for exact managed fractions when integrating with the wider PeterO.Numbers ecosystem. Account for heap allocation and denominator growth.
- **GMP** for exact workloads that can take a native dependency. Include setup and complete result export when comparing end-to-end costs.

## Beta.3 reliability examples

Run `dotnet run --project samples/Applications -c Release -- SafeNumericalApi MemoryBoundedBatch ParallelExactStatistics PrecisionAndMemory`.
The scenarios demonstrate bounded API ingress, an accepted-prefix exact batch,
independent paired statistics with atomic merges, and a six-type comparison of
stored operand payload and prepared reduction error/allocation. The fixed payload
figures exclude array headers and working state. Rational libraries carry
variable-size integer storage. The existing six applications remain available.
