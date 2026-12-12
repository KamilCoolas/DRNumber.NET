using System.Numerics;
using BenchmarkDotNet.Attributes;
using DRNumber;

public abstract partial class Workloads<T, TOps>
{
    private void CheckCompleteWorkloads()
    {
        Check(CompleteUnitConversion() == TOps.Bits(TOps.Fraction(125, 36, Policy)), "km/h to m/s");
        Check(CompleteExactRatio() == TOps.Bits(TOps.Fraction(35, 46, Policy)), "exact ratio");
        Check(CompleteMixedRatio() == TOps.Bits(TOps.Fraction(3, 7, Policy)), "mixed ratio");
        Check(CompleteVariance() == TOps.Bits(TOps.Fraction(2, 3, Policy)), "variance");
        Check(CompleteSharedReduction() == TOps.Bits(TOps.Fraction(6, 7, Policy)), "shared denominator");
        Check(CompleteChangingReduction() == TOps.Bits(TOps.Fraction(131, 231, Policy)), "changing denominator");
        Check(CompleteWideScale() == TOps.Bits(TOps.BigFraction(BigInteger.One << 609, 1, Policy)), "wide scale");
        Check(CompleteCancellation() == TOps.Bits(TOps.Fraction(1, 3, Policy)), "cancellation");
    }

    [Benchmark, BenchmarkCategory("checkpoint")]
    public UInt128 CompleteUnitConversion()
    {
        T metres = TOps.Multiply(TOps.FromDecimal(12.5m), TOps.FromInt64(1000), Policy);
        return EncodeCheckpoint(TOps.Divide(metres, TOps.FromInt64(3600), Policy));
    }

    [Benchmark, BenchmarkCategory("checkpoint")]
    public UInt128 CompleteExactRatio()
    {
        T ratio = TOps.Divide(TOps.FromInt64(17), TOps.FromInt64(23), Policy);
        return EncodeCheckpoint(TOps.Add(ratio, TOps.Fraction(1, 46, Policy), Policy));
    }

    [Benchmark, BenchmarkCategory("checkpoint")]
    public UInt128 CompleteMixedRatio()
    {
        T ratio = TOps.Divide(TOps.FromDouble(0.5), TOps.Fraction(1, 3, Policy), Policy);
        return EncodeCheckpoint(TOps.Multiply(ratio, TOps.Fraction(2, 7, Policy), Policy));
    }

    [Benchmark, BenchmarkCategory("checkpoint")]
    public UInt128 CompleteVariance()
    {
        T[] observations = [TOps.FromInt64(1), TOps.FromInt64(2), TOps.FromInt64(3)];
        return EncodeCheckpoint(TOps.Variance(observations, Policy));
    }

    [Benchmark, BenchmarkCategory("checkpoint")]
    public UInt128 CompleteSharedReduction() => EncodeCheckpoint(
        TOps.Add(TOps.Add(TOps.Fraction(1, 7, Policy), TOps.Fraction(2, 7, Policy), Policy),
            TOps.Fraction(3, 7, Policy), Policy));

    [Benchmark, BenchmarkCategory("checkpoint")]
    public UInt128 CompleteChangingReduction() => EncodeCheckpoint(
        TOps.Add(TOps.Add(TOps.Fraction(1, 3, Policy), TOps.Fraction(1, 7, Policy), Policy),
            TOps.Fraction(1, 11, Policy), Policy));

    [Benchmark, BenchmarkCategory("checkpoint")]
    public UInt128 CompleteWideScale()
    {
        T input = TOps.BigFraction(BigInteger.One << 610, 1, Policy);
        return EncodeCheckpoint(TOps.Divide(input, TOps.FromInt64(2), Policy));
    }

    [Benchmark, BenchmarkCategory("checkpoint")]
    public UInt128 CompleteCancellation()
    {
        BigInteger magnitude = BigInteger.One << 610;
        var accumulator = new ExactAccumulator();
        TOps.Accumulate(accumulator, TOps.BigFraction(magnitude, 1, Policy));
        TOps.Accumulate(accumulator, TOps.Fraction(1, 3, Policy));
        TOps.Accumulate(accumulator, TOps.BigFraction(-magnitude, 1, Policy));
        return EncodeCheckpoint(TOps.Round(accumulator, Policy));
    }

    private static UInt128 EncodeCheckpoint(T result)
    {
        Span<byte> destination = stackalloc byte[16];
        TOps.Write(result, destination);
        return TOps.Bits(TOps.Read(destination[..TOps.ByteSize]));
    }
}
