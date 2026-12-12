using System.Globalization;
using System.Numerics;
using System.Text.Json;
using BenchmarkDotNet.Attributes;
using DRNumber;

[MemoryDiagnoser]
[GenericTypeArguments(typeof(DRNumber64), typeof(Ops64))]
[GenericTypeArguments(typeof(DRNumber128), typeof(Ops128))]
public class LifecycleControls<T, TOps>
    where T : struct, ISpanFormattable, ISpanParsable<T>
    where TOps : struct, IOps<T>
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private BigInteger largeInteger;
    private T third;
    private byte[] json = [];

    [GlobalSetup]
    public void Setup()
    {
        largeInteger = (BigInteger.One << 240) + 1;
        third = TOps.Fraction(1, 3, Rounding.BestFraction);
        json = JsonSerializer.SerializeToUtf8Bytes(Enumerable.Repeat(third, 256).ToArray());
        var integer = TOps.Fraction(12345, 1, Rounding.BestFraction);
        var reduced = TOps.Fraction(-1, 3, Rounding.BestFraction);
        var largeRounded = TOps.BigFraction(largeInteger - 1, BigInteger.One, Rounding.Binary);
        var (count, head, tail) = LargeJsonArray();
        if (ParseInteger() != TOps.Bits(integer) || ParseReducedFraction() != TOps.Bits(reduced) ||
            ParseMalformed() || InexactBigInteger() != TOps.Bits(largeRounded) ||
            FormatShortBuffer() || FormatExactBuffer() != ('1' << 8 | '3') ||
            count != 256 || head != TOps.Bits(third) || tail != head)
            throw new InvalidOperationException("Lifecycle control validation.");
    }

    [Benchmark]
    public UInt128 ParseInteger() => TOps.Bits(T.Parse("12345".AsSpan(), Culture));

    [Benchmark]
    public UInt128 ParseReducedFraction() => TOps.Bits(T.Parse(" 21 / -63 ".AsSpan(), Culture));

    [Benchmark]
    public bool ParseMalformed() => T.TryParse("1.234e+".AsSpan(), Culture, out _);

    [Benchmark]
    public UInt128 InexactBigInteger() => TOps.Bits(TOps.BigFraction(largeInteger, BigInteger.One, Rounding.Binary));

    [Benchmark]
    public bool FormatShortBuffer()
    {
        Span<char> destination = stackalloc char[2];
        return third.TryFormat(destination, out _, "G", Culture);
    }

    [Benchmark]
    public int FormatExactBuffer()
    {
        Span<char> destination = stackalloc char[3];
        return third.TryFormat(destination, out int written, "G", Culture) && written == 3
            ? destination[0] << 8 | destination[2]
            : 0;
    }

    [Benchmark]
    public (int Length, UInt128 First, UInt128 Last) LargeJsonArray()
    {
        var values = JsonSerializer.Deserialize<T[]>(json)!;
        return (values.Length, TOps.Bits(values[0]), TOps.Bits(values[^1]));
    }
}
