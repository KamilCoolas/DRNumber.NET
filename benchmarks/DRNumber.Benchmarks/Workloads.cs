using System.Globalization;
using System.Numerics;
using BenchmarkDotNet.Attributes;
using DRNumber;

public class Width64 : Workloads<DRNumber64, Ops64>;
public class Width128 : Workloads<DRNumber128, Ops128>;

[MemoryDiagnoser]
public abstract partial class Workloads<T, TOps>
    where T : struct, ISpanFormattable, IEquatable<T>, IComparable<T>
    where TOps : struct, IOps<T>
{
    [Params(Rounding.BestFraction, Rounding.Binary)]
    public Rounding Policy { get; set; }

    private T half;
    private T one;
    private T third;
    private T fifth;
    private T sameDenominator;
    private T seven;
    private T oddBinaryDivisor;
    private T minNormal;
    private T ordinaryDivisor;
    private T boundaryDividend;
    private T nearLimitA;
    private T nearLimitB;
    private T wideA;
    private T wideB;
    private T[] data = [];
    private T[] weights = [];
    private string text = "";
    private readonly byte[] bytes = new byte[16];
    private readonly CultureInfo culture = CultureInfo.InvariantCulture;

    [GlobalSetup]
    public void Setup()
    {
        one = TOps.FromInt64(1);
        seven = TOps.FromInt64(7);
        half = TOps.FromDouble(0.5);
        third = TOps.Fraction(1, 3, Rounding.BestFraction);
        fifth = TOps.Fraction(1, 5, Rounding.BestFraction);
        sameDenominator = TOps.Fraction(4, 3, Rounding.BestFraction);
        SetupRationalArithmetic();
        long limit = (1L << TOps.FractionField) - 1;
        nearLimitA = TOps.Fraction(limit - 24, limit - 38, Rounding.BestFraction);
        nearLimitB = TOps.Fraction(limit - 70, limit - 80, Rounding.BestFraction);
        BigInteger scale = BigInteger.One << (TOps.BinaryPrecision - 2);
        ordinaryDivisor = TOps.BigFraction(scale + 123457, scale, Rounding.Binary);
        int edgeShift = TOps.ByteSize == 8 ? 58 : 558;
        boundaryDividend = TOps.BigFraction(scale + 7654321, scale << edgeShift, Rounding.Binary);
        minNormal = TOps.BigFraction(1, BigInteger.One << (TOps.ByteSize == 8 ? 1022 : 16382), Rounding.Binary);
        oddBinaryDivisor = TOps.BigFraction(scale - 1, 1, Rounding.Binary);
        wideA = TOps.BigFraction((scale + 7654321) << 610, scale, Rounding.Binary);
        wideB = TOps.BigFraction(scale + 123457, scale << 137, Rounding.Binary);
        data = Enumerable.Range(1, 16).Select(i => TOps.Fraction(i, 7, Rounding.BestFraction)).ToArray();
        weights = Enumerable.Range(1, 16).Select(i => TOps.Fraction(i, 13, Rounding.BestFraction)).ToArray();
        text = third.ToString("R", culture);
        TOps.Write(third, bytes);

        Check(TOps.Value(TOps.Add(half, half, Policy)) == (1, 1), "binary exact");
        Check(TOps.Value(TOps.Multiply(third, TOps.FromInt64(3), Policy)) == (1, 1), "rational exact");
        Check(TOps.Bits(TOps.Subtract(wideA, wideA, Policy)) == 0, "wide cancellation");
        Check(Parse() == TOps.Bits(third) && ReadBytes() == TOps.Bits(third), "round trips");
        Check(TOps.Bits(DotState()) == TOps.Bits(TOps.Fraction(1496, 91, Policy)), "exact dot");
        Check(TOps.Bits(SumState()) == TOps.Bits(TOps.Fraction(136, 7, Policy)), "exact sum");
        Check(Variance() == TOps.Bits(TOps.Fraction(85, 196, Policy)), "population variance");
        Check(CheckedEqual(), "hash and numerical equality");
        CheckCompleteWorkloads();
        SetupLifecycle();
    }

    [Benchmark, BenchmarkCategory("conversion")] public UInt128 FromInteger() => TOps.Bits(TOps.FromInt64(123_456_789));
    [Benchmark, BenchmarkCategory("conversion")] public UInt128 FromDouble() => TOps.Bits(TOps.FromDouble(0.1));
    [Benchmark, BenchmarkCategory("conversion")] public UInt128 FromDecimal() => TOps.Bits(TOps.FromDecimal(12.345m));
    [Benchmark, BenchmarkCategory("conversion")] public UInt128 FractionConstruction() => TOps.Bits(TOps.Fraction(123_456_789, 1_000_000_007, Policy));
    [Benchmark, BenchmarkCategory("prepared")] public UInt128 BinaryExactAdd() => TOps.Bits(TOps.Add(half, one, Policy));
    [Benchmark, BenchmarkCategory("division")] public UInt128 BinaryDyadicDivide() => TOps.Bits(TOps.Divide(one, half, Policy));
    [Benchmark, BenchmarkCategory("division")] public UInt128 BinaryOrdinaryDivide() => TOps.Bits(TOps.Divide(one, ordinaryDivisor, Policy));
    [Benchmark, BenchmarkCategory("division")] public UInt128 BinaryBoundaryDivide() => TOps.Bits(TOps.Divide(boundaryDividend, ordinaryDivisor, Policy));
    [Benchmark, BenchmarkCategory("division")] public UInt128 BinarySubnormalDivide() => TOps.Bits(TOps.Divide(minNormal, seven, Policy));
    [Benchmark, BenchmarkCategory("division")] public UInt128 RationalDivide() => TOps.Bits(TOps.Divide(third, fifth, Policy));
    [Benchmark, BenchmarkCategory("division")] public UInt128 MixedDivide() => TOps.Bits(TOps.Divide(half, third, Policy));
    [Benchmark, BenchmarkCategory("prepared")] public UInt128 BinarySubtract() => TOps.Bits(TOps.Subtract(one, half, Policy));
    [Benchmark, BenchmarkCategory("prepared")] public UInt128 BinaryMultiply() => TOps.Bits(TOps.Multiply(half, wideB, Policy));
    [Benchmark, BenchmarkCategory("prepared")] public UInt128 BinaryExactDivide() => TOps.Bits(TOps.Divide(one, seven, Policy));
    [Benchmark, BenchmarkCategory("prepared")] public UInt128 BinaryInexactDivide() => TOps.Bits(TOps.Divide(one, oddBinaryDivisor, Policy));
    [Benchmark, BenchmarkCategory("prepared")] public UInt128 RationalCommonAdd() => TOps.Bits(TOps.Add(third, sameDenominator, Policy));
    [Benchmark, BenchmarkCategory("prepared")] public UInt128 RationalUnrelatedMultiply() => TOps.Bits(TOps.Multiply(nearLimitA, nearLimitB, Policy));
    [Benchmark, BenchmarkCategory("prepared")] public UInt128 RationalExactMultiply() => TOps.Bits(TOps.Multiply(third, fifth, Policy));
    [Benchmark, BenchmarkCategory("prepared")] public UInt128 MixedAdd() => TOps.Bits(TOps.Add(half, third, Policy));
    [Benchmark, BenchmarkCategory("prepared")] public UInt128 WideCancellation() => TOps.Bits(TOps.Subtract(wideA, wideA, Policy));
    [Benchmark, BenchmarkCategory("prepared")] public UInt128 WideBinaryDivide() => TOps.Bits(TOps.Divide(wideA, wideB, Policy));
    [Benchmark, BenchmarkCategory("prepared")] public UInt128 Compare() => fifth.CompareTo(third) < 0 ? 1u : 0u;
    [Benchmark, BenchmarkCategory("prepared")] public UInt128 Equality() => third.Equals(sameDenominator) ? 1u : 0u;
    [Benchmark, BenchmarkCategory("prepared")] public UInt128 Hash() => unchecked((uint)third.GetHashCode());
    [Benchmark, BenchmarkCategory("interop")] public UInt128 Parse() => TOps.Bits(TOps.Parse(text, culture));
    [Benchmark, BenchmarkCategory("interop")] public UInt128 Format() => (uint)third.ToString("R", culture).Length;
    [Benchmark, BenchmarkCategory("interop")]
    public UInt128 WriteBytes()
    {
        Span<byte> destination = stackalloc byte[16];
        return TOps.Write(third, destination) ? (uint)(destination[0] + destination[TOps.ByteSize - 1]) : 0;
    }

    [Benchmark, BenchmarkCategory("interop")] public UInt128 ReadBytes() => TOps.Bits(TOps.Read(bytes.AsSpan(0, TOps.ByteSize)));
    [Benchmark, BenchmarkCategory("reduction")] public UInt128 Accumulation() => TOps.Bits(SumState());
    [Benchmark, BenchmarkCategory("reduction")] public UInt128 Dot() => TOps.Bits(DotState());
    [Benchmark, BenchmarkCategory("reduction")] public UInt128 Variance() => TOps.Bits(TOps.Variance(data, Policy));

    [Benchmark, BenchmarkCategory("complete")]
    public UInt128 Invoice()
    {
        var subtotal = TOps.Multiply(TOps.FromDecimal(19.95m), TOps.FromInt64(3), Policy);
        var discount = TOps.Multiply(subtotal, TOps.Fraction(1, 7, Policy), Policy);
        var result = TOps.Subtract(subtotal, discount, Policy);
        Span<byte> destination = stackalloc byte[16];
        TOps.Write(result, destination);
        return TOps.Bits(TOps.Read(destination[..TOps.ByteSize]));
    }

    private T SumState()
    {
        var sum = new ExactAccumulator();
        foreach (var value in data)
            TOps.Accumulate(sum, value);
        return TOps.Round(sum, Policy);
    }

    private T DotState()
    {
        var sum = new ExactAccumulator();
        for (int i = 0; i < data.Length; i++)
            TOps.AccumulateProduct(sum, data[i], weights[i]);
        return TOps.Round(sum, Policy);
    }

    private bool CheckedEqual()
    {
        var alternate = TOps.Read(bytes.AsSpan(0, TOps.ByteSize));
        return third.Equals(alternate) && third.GetHashCode() == alternate.GetHashCode();
    }

    private static void Check(bool success, string detail)
    {
        if (!success)
            throw new InvalidOperationException($"Workload validation: {detail}");
    }
}

public interface IOps<T>
{
    static abstract int ByteSize { get; }
    static abstract int FractionField { get; }
    static abstract int BinaryPrecision { get; }
    static abstract T FromInt64(long value);
    static abstract T FromInt128(Int128 value);
    static abstract T FromUInt128(UInt128 value);
    static abstract T FromDouble(double value);
    static abstract T FromDecimal(decimal value);
    static abstract T Fraction(long n, long d, Rounding policy);
    static abstract T BigFraction(BigInteger n, BigInteger d, Rounding policy);
    static abstract T Add(T a, T b, Rounding policy);
    static abstract T Subtract(T a, T b, Rounding policy);
    static abstract T Multiply(T a, T b, Rounding policy);
    static abstract T Divide(T a, T b, Rounding policy);
    static abstract UInt128 Bits(T value);
    static abstract T FromBits(UInt128 bits);
    static abstract (BigInteger, BigInteger) Value(T value);
    static abstract T Parse(string text, IFormatProvider provider);
    static abstract bool Write(T value, Span<byte> output);
    static abstract T Read(ReadOnlySpan<byte> bytes);
    static abstract void Accumulate(ExactAccumulator sum, T value);
    static abstract void AccumulateProduct(ExactAccumulator sum, T a, T b);
    static abstract T Round(ExactAccumulator sum, Rounding policy);
    static abstract T Variance(T[] data, Rounding policy);
}

public readonly struct Ops64 : IOps<DRNumber64>
{
    public static int ByteSize => DRNumber64.ByteSize;
    public static int FractionField => 28;
    public static int BinaryPrecision => 52;
    public static DRNumber64 FromInt64(long value) => DRNumber64.FromInt64(value);
    public static DRNumber64 FromInt128(Int128 value) => (DRNumber64)value;
    public static DRNumber64 FromUInt128(UInt128 value) => (DRNumber64)value;
    public static DRNumber64 FromDouble(double value) => DRNumber64.FromDouble(value);
    public static DRNumber64 FromDecimal(decimal value) => DRNumber64.FromDecimal(value);
    public static DRNumber64 Fraction(long n, long d, Rounding policy) => DRNumber64.FromFraction(n, d, policy);
    public static DRNumber64 BigFraction(BigInteger n, BigInteger d, Rounding policy) => DRNumber64.FromFraction(n, d, policy);
    public static DRNumber64 Add(DRNumber64 a, DRNumber64 b, Rounding policy) => DRNumber64.Add(a, b, policy);
    public static DRNumber64 Subtract(DRNumber64 a, DRNumber64 b, Rounding policy) => DRNumber64.Subtract(a, b, policy);
    public static DRNumber64 Multiply(DRNumber64 a, DRNumber64 b, Rounding policy) => DRNumber64.Multiply(a, b, policy);
    public static DRNumber64 Divide(DRNumber64 a, DRNumber64 b, Rounding policy) => DRNumber64.Divide(a, b, policy);
    public static UInt128 Bits(DRNumber64 value) => value.Bits;
    public static DRNumber64 FromBits(UInt128 bits) => DRNumber64.FromBits((ulong)bits);
    public static (BigInteger, BigInteger) Value(DRNumber64 value) => value.AsFraction();
    public static DRNumber64 Parse(string text, IFormatProvider provider) => DRNumber64.Parse(text, provider);
    public static bool Write(DRNumber64 value, Span<byte> output) => value.TryWriteBytes(output);
    public static DRNumber64 Read(ReadOnlySpan<byte> bytes) => DRNumber64.FromBytes(bytes);
    public static void Accumulate(ExactAccumulator sum, DRNumber64 value) => sum.Add(value);
    public static void AccumulateProduct(ExactAccumulator sum, DRNumber64 a, DRNumber64 b) => sum.AddProduct(a, b);
    public static DRNumber64 Round(ExactAccumulator sum, Rounding policy) => sum.ToDRNumber64(policy);
    public static DRNumber64 Variance(DRNumber64[] data, Rounding policy) => Statistics64.PopulationVariance(data, policy);
}

public readonly struct Ops128 : IOps<DRNumber128>
{
    public static int ByteSize => DRNumber128.ByteSize;
    public static int FractionField => 58;
    public static int BinaryPrecision => 112;
    public static DRNumber128 FromInt64(long value) => DRNumber128.FromInt64(value);
    public static DRNumber128 FromInt128(Int128 value) => (DRNumber128)value;
    public static DRNumber128 FromUInt128(UInt128 value) => (DRNumber128)value;
    public static DRNumber128 FromDouble(double value) => DRNumber128.FromDouble(value);
    public static DRNumber128 FromDecimal(decimal value) => DRNumber128.FromDecimal(value);
    public static DRNumber128 Fraction(long n, long d, Rounding policy) => DRNumber128.FromFraction(n, d, policy);
    public static DRNumber128 BigFraction(BigInteger n, BigInteger d, Rounding policy) => DRNumber128.FromFraction(n, d, policy);
    public static DRNumber128 Add(DRNumber128 a, DRNumber128 b, Rounding policy) => DRNumber128.Add(a, b, policy);
    public static DRNumber128 Subtract(DRNumber128 a, DRNumber128 b, Rounding policy) => DRNumber128.Subtract(a, b, policy);
    public static DRNumber128 Multiply(DRNumber128 a, DRNumber128 b, Rounding policy) => DRNumber128.Multiply(a, b, policy);
    public static DRNumber128 Divide(DRNumber128 a, DRNumber128 b, Rounding policy) => DRNumber128.Divide(a, b, policy);
    public static UInt128 Bits(DRNumber128 value) => value.Bits;
    public static DRNumber128 FromBits(UInt128 bits) => DRNumber128.FromBits(bits);
    public static (BigInteger, BigInteger) Value(DRNumber128 value) => value.AsFraction();
    public static DRNumber128 Parse(string text, IFormatProvider provider) => DRNumber128.Parse(text, provider);
    public static bool Write(DRNumber128 value, Span<byte> output) => value.TryWriteBytes(output);
    public static DRNumber128 Read(ReadOnlySpan<byte> bytes) => DRNumber128.FromBytes(bytes);
    public static void Accumulate(ExactAccumulator sum, DRNumber128 value) => sum.Add(value);
    public static void AccumulateProduct(ExactAccumulator sum, DRNumber128 a, DRNumber128 b) => sum.AddProduct(a, b);
    public static DRNumber128 Round(ExactAccumulator sum, Rounding policy) => sum.ToDRNumber128(policy);
    public static DRNumber128 Variance(DRNumber128[] data, Rounding policy) => Statistics128.PopulationVariance(data, policy);
}
