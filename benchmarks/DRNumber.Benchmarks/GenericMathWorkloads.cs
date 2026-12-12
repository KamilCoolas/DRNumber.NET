using System.Globalization;
using System.Numerics;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using DRNumber;

public interface IDirectNumber<T>
{
    static abstract T Add(T x, T y);
    static abstract T Divide(T x, T y);
    static abstract T Remainder(T x, T y);
    static abstract T FromDecimal(decimal value);
    static abstract int Lifecycle(ReadOnlySpan<byte> input, T divisor);
}

public readonly struct DirectNumber64 : IDirectNumber<DRNumber64>
{
    public static DRNumber64 Add(DRNumber64 x, DRNumber64 y) => x + y;
    public static DRNumber64 Divide(DRNumber64 x, DRNumber64 y) => x / y;
    public static DRNumber64 Remainder(DRNumber64 x, DRNumber64 y) => x % y;
    public static DRNumber64 FromDecimal(decimal value) => DRNumber64.FromDecimal(value);
    public static int Lifecycle(ReadOnlySpan<byte> input, DRNumber64 divisor)
    {
        var quotient = DRNumber64.Parse(input, CultureInfo.InvariantCulture) / divisor;
        Span<byte> result = stackalloc byte[48];
        return quotient.TryFormat(result, out int written, "F6", CultureInfo.InvariantCulture)
            ? (written << 8) | result[0] : 0;
    }
}

public readonly struct DirectNumber128 : IDirectNumber<DRNumber128>
{
    public static DRNumber128 Add(DRNumber128 x, DRNumber128 y) => x + y;
    public static DRNumber128 Divide(DRNumber128 x, DRNumber128 y) => x / y;
    public static DRNumber128 Remainder(DRNumber128 x, DRNumber128 y) => x % y;
    public static DRNumber128 FromDecimal(decimal value) => DRNumber128.FromDecimal(value);
    public static int Lifecycle(ReadOnlySpan<byte> input, DRNumber128 divisor)
    {
        var quotient = DRNumber128.Parse(input, CultureInfo.InvariantCulture) / divisor;
        Span<byte> result = stackalloc byte[48];
        return quotient.TryFormat(result, out int written, "F6", CultureInfo.InvariantCulture)
            ? (written << 8) | result[0] : 0;
    }
}

[MemoryDiagnoser]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[GenericTypeArguments(typeof(DRNumber64), typeof(DirectNumber64))]
[GenericTypeArguments(typeof(DRNumber128), typeof(DirectNumber128))]
public class WidthGenericMath<T, TDirect> where T : struct, INumber<T> where TDirect : struct, IDirectNumber<T>
{
    private T x;
    private T y;
    private decimal source;
    private byte[] text = [];

    [GlobalSetup]
    public void Setup()
    {
        x = T.Parse("13/17", CultureInfo.InvariantCulture);
        y = T.Parse("7/23", CultureInfo.InvariantCulture);
        source = 12.345m;
        text = "1234.125"u8.ToArray();
        if (GenericAdd() != DirectAdd() || GenericDivide() != DirectDivide() ||
            GenericRemainder() != DirectRemainder() || GenericFromDecimal() != DirectFromDecimal() ||
            GenericLifecycle() == 0 || GenericLifecycle() != DirectLifecycle())
            throw new InvalidOperationException("Generic and direct benchmark outputs differ.");
    }

    [Benchmark(Baseline = true), BenchmarkCategory("Add")]
    public T DirectAdd() => TDirect.Add(x, y);

    [Benchmark, BenchmarkCategory("Add")]
    public T GenericAdd() => x + y;

    [Benchmark(Baseline = true), BenchmarkCategory("Divide")]
    public T DirectDivide() => TDirect.Divide(x, y);

    [Benchmark, BenchmarkCategory("Divide")]
    public T GenericDivide() => x / y;

    [Benchmark(Baseline = true), BenchmarkCategory("Remainder")]
    public T DirectRemainder() => TDirect.Remainder(x, y);

    [Benchmark, BenchmarkCategory("Remainder")]
    public T GenericRemainder() => x % y;

    [Benchmark(Baseline = true), BenchmarkCategory("Decimal")]
    public T DirectFromDecimal() => TDirect.FromDecimal(source);

    [Benchmark, BenchmarkCategory("Decimal")]
    public T GenericFromDecimal() => T.CreateChecked(source);

    [Benchmark(Baseline = true), BenchmarkCategory("Utf8Lifecycle")]
    public int DirectLifecycle() => TDirect.Lifecycle(text, y);

    [Benchmark, BenchmarkCategory("Utf8Lifecycle")]
    public int GenericLifecycle()
    {
        T quotient = T.Parse(text, CultureInfo.InvariantCulture) / y;
        Span<byte> result = stackalloc byte[48];
        return quotient.TryFormat(result, out int written, "F6", CultureInfo.InvariantCulture)
            ? (written << 8) | result[0] : 0;
    }
}
