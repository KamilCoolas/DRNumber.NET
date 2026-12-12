using System.Numerics;
using BenchmarkDotNet.Attributes;
using DRNumber;

[MemoryDiagnoser]
public class WidthRemainder
{
    private DRNumber64 x64, y64;
    private DRNumber128 x128, y128, huge, tiny, evenModulus, wideModulus;

    [Params(Rounding.BestFraction, Rounding.Binary)]
    public Rounding Policy { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        x64 = DRNumber64.FromFraction(13, 17);
        y64 = DRNumber64.FromFraction(7, 23);
        x128 = DRNumber128.FromFraction(13, 17);
        y128 = DRNumber128.FromFraction(7, 23);
        huge = DRNumber128.FromBigInteger((BigInteger.One << 12000) + (BigInteger.One << 11900));
        tiny = DRNumber128.FromFraction(7, BigInteger.One << 12000);
        evenModulus = DRNumber128.FromBigInteger(22);
        wideModulus = DRNumber128.FromBigInteger((BigInteger.One << 104) + 77);
    }

    [Benchmark] public DRNumber64 Rational64() => DRNumber64.Remainder(x64, y64, Policy);
    [Benchmark] public DRNumber128 Rational128() => DRNumber128.Remainder(x128, y128, Policy);
    [Benchmark] public DRNumber128 LargeQuotient128() => DRNumber128.Remainder(huge, evenModulus, Policy);
    [Benchmark] public DRNumber128 WideModulus128() => DRNumber128.Remainder(huge, wideModulus, Policy);
    [Benchmark] public DRNumber128 ZeroQuotient128() => DRNumber128.Remainder(tiny, y128, Policy);
}
