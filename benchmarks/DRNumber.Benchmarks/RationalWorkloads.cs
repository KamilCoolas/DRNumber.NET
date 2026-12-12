using BenchmarkDotNet.Attributes;
using DRNumber;

public abstract partial class Workloads<T, TOps>
{
    private T seventh, sharedA, sharedB, sharedNegative, nearby, wideScale;
    private T highScaleA, highScaleB, highScaleNearby, overflowCarry, crossA, crossB, minSubnormal;
    private T inexactA, inexactB, highInexactA, highInexactB, highInexactNegative;
    private T reducedA, reducedB, normalizedA, normalizedB;

    private void SetupRationalArithmetic()
    {
        int field = TOps.FractionField, bias = field == 28 ? 32 : 512;
        ulong limit = (1UL << field) - 1;
        seventh = TOps.Fraction(1, 7, Rounding.BestFraction);
        sharedA = Raw(11, 17, -3);
        sharedB = Raw(5, 17, -3);
        sharedNegative = Raw(7, 17, -3, negative: true);
        nearby = Raw(5, 17, 0);
        wideScale = Raw(limit, 17, bias - 1);
        highScaleA = Raw(11, 17, bias - 8);
        highScaleB = Raw(13, 17, bias - 8);
        highScaleNearby = Raw(13, 17, bias - 5);
        overflowCarry = Raw(limit - 2, limit, 0);
        inexactA = Raw(limit, limit - 2, 0);
        inexactB = Raw(limit - 1, limit - 2, 0);
        highInexactA = Raw(limit, limit - 2, bias - 1);
        highInexactB = Raw(limit - 1, limit - 2, bias - 1);
        highInexactNegative = Raw(limit - 1, limit - 2, bias - 1, negative: true);
        crossA = Raw(limit - 2, 5, -1);
        crossB = Raw(7, limit - 2, 0);
        minSubnormal = TOps.FromBits(1);
        reducedA = Raw(12, 21, -2);
        reducedB = Raw(10, 35, -1);
        normalizedA = Raw(4, 17, -2);
        normalizedB = Raw(3, 17, 0);

        T Raw(ulong n, ulong d, int exponent, bool negative = false)
        {
            int width = TOps.ByteSize * 8;
            UInt128 mode = UInt128.One << (width - 1);
            UInt128 sign = negative ? mode >> 1 : 0;
            return TOps.FromBits(mode | sign | ((UInt128)(exponent & (2 * bias - 1)) << (2 * field)) |
                ((UInt128)n << field) | d);
        }
    }

    [Benchmark, BenchmarkCategory("rational")]
    public UInt128 RationalRawCommonAdd() => TOps.Bits(TOps.Add(sharedA, sharedB, Policy));

    [Benchmark, BenchmarkCategory("rational")]
    public UInt128 RationalRawCommonSubtract() => TOps.Bits(TOps.Subtract(sharedA, sharedNegative, Policy));

    [Benchmark, BenchmarkCategory("rational")]
    public UInt128 RationalRawCommonCancel() => TOps.Bits(TOps.Subtract(sharedA, sharedA, Policy));

    [Benchmark, BenchmarkCategory("rational")]
    public UInt128 RationalCommonCarry() => TOps.Bits(TOps.Add(overflowCarry, overflowCarry, Policy));

    [Benchmark, BenchmarkCategory("rational")]
    public UInt128 RationalSharedInexact() => TOps.Bits(TOps.Add(inexactA, inexactB, Policy));

    [Benchmark, BenchmarkCategory("rational")]
    public UInt128 RationalHighSharedInexact() => TOps.Bits(TOps.Add(highInexactA, highInexactB, Policy));

    [Benchmark, BenchmarkCategory("rational")]
    public UInt128 RationalHighSharedInexactSubtract() => TOps.Bits(TOps.Subtract(highInexactA, highInexactNegative, Policy));

    [Benchmark, BenchmarkCategory("rational")]
    public UInt128 RationalNearbyScale() => TOps.Bits(TOps.Subtract(sharedA, nearby, Policy));

    [Benchmark, BenchmarkCategory("rational")]
    public UInt128 RationalWideScale() => TOps.Bits(TOps.Add(sharedA, wideScale, Policy));

    [Benchmark, BenchmarkCategory("rational")]
    public UInt128 RationalHighScaleAdd() => TOps.Bits(TOps.Add(highScaleA, highScaleB, Policy));

    [Benchmark, BenchmarkCategory("rational")]
    public UInt128 RationalHighNearbyScale() => TOps.Bits(TOps.Add(highScaleA, highScaleNearby, Policy));

    [Benchmark, BenchmarkCategory("rational")]
    public UInt128 RationalReducedCommonAdd() => TOps.Bits(TOps.Add(reducedA, reducedB, Policy));

    [Benchmark, BenchmarkCategory("rational")]
    public UInt128 RationalNormalizedScaleAdd() => TOps.Bits(TOps.Add(normalizedA, normalizedB, Policy));

    [Benchmark, BenchmarkCategory("rational")]
    public UInt128 RationalUnrelatedAdd() => TOps.Bits(TOps.Add(third, seventh, Policy));

    [Benchmark, BenchmarkCategory("rational")]
    public UInt128 RationalCrossMultiply() => TOps.Bits(TOps.Multiply(crossA, crossB, Policy));

    [Benchmark, BenchmarkCategory("rational")]
    public UInt128 RationalCrossDivide() => TOps.Bits(TOps.Divide(crossA, crossA, Policy));

    [Benchmark, BenchmarkCategory("mixed")]
    public UInt128 MixedSubtract() => TOps.Bits(TOps.Subtract(half, third, Policy));

    [Benchmark, BenchmarkCategory("mixed")]
    public UInt128 MixedMultiply() => TOps.Bits(TOps.Multiply(half, third, Policy));

    [Benchmark, BenchmarkCategory("mixed")]
    public UInt128 ReverseMixedAdd() => TOps.Bits(TOps.Add(third, half, Policy));

    [Benchmark, BenchmarkCategory("mixed")]
    public UInt128 ReverseMixedSubtract() => TOps.Bits(TOps.Subtract(third, half, Policy));

    [Benchmark, BenchmarkCategory("mixed")]
    public UInt128 ReverseMixedMultiply() => TOps.Bits(TOps.Multiply(third, half, Policy));

    [Benchmark, BenchmarkCategory("mixed")]
    public UInt128 ReverseMixedDivide() => TOps.Bits(TOps.Divide(third, half, Policy));

    [Benchmark, BenchmarkCategory("mixed")]
    public UInt128 MixedWideAdd() => TOps.Bits(TOps.Add(wideA, third, Policy));

    [Benchmark, BenchmarkCategory("mixed")]
    public UInt128 MixedSubnormalMultiply() => TOps.Bits(TOps.Multiply(minSubnormal, third, Policy));

    [Benchmark, BenchmarkCategory("mixed")]
    public UInt128 MixedZeroAdd() => TOps.Bits(TOps.Add(default, third, Policy));

    [Benchmark, BenchmarkCategory("mixed")]
    public UInt128 MixedIdentityMultiply() => TOps.Bits(TOps.Multiply(third, one, Policy));
}
