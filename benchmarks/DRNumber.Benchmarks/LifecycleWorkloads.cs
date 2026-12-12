using System.Globalization;
using System.Numerics;
using System.Text.Json;
using BenchmarkDotNet.Attributes;
using DRNumber;

public abstract partial class Workloads<T, TOps>
{
    private readonly CultureInfo french = CultureInfo.GetCultureInfo("fr-FR");
    private readonly string longText = "1" + new string('0', 180) + "e-180";
    private byte[] jsonWord = [];
    private byte[] jsonArray = [];
    private decimal[] decimals = [];

    private void SetupLifecycle()
    {
        jsonWord = JsonSerializer.SerializeToUtf8Bytes(third);
        jsonArray = JsonSerializer.SerializeToUtf8Bytes(new[] { third, fifth, half, one });
        decimals = Enumerable.Range(0, 29).Select(scale => new decimal(12345, 0, 0, false, (byte)scale)).ToArray();
        Check(ParseShortDecimal() == TOps.Bits(TOps.Fraction(985, 8, Policy)), "short decimal");
        Check(ParseScientific() == TOps.Bits(TOps.Fraction(1, 8, Policy)), "scientific");
        Check(ParseFrench() == TOps.Bits(TOps.Fraction(5, 4, Policy)), "culture");
        Check(ParsePromoted() == TOps.Bits(one), "promoted parse");
        Check(JsonReadWord() == TOps.Bits(third), "JSON raw word");
        Check(JsonReadNumber() == TOps.Bits(TOps.Fraction(1, 10, Policy)), "JSON numeric");
        Check(FormatRawSpan() == Stamp(text), "raw span");
        Check(FormatGeneralSpan() == Stamp("1/3"), "general span");
        Check(FormatFixedSpan() == Stamp("0.333333"), "fixed span");
        Check(CompleteParseArithmeticFormat() == Stamp("1.250000"), "text lifecycle");
        Check(CompleteJsonLifecycle() == (uint)JsonSerializer.SerializeToUtf8Bytes(one).Length, "JSON lifecycle");
    }

    [Benchmark, BenchmarkCategory("conversion")]
    public UInt128 DecimalScale28() => TOps.Bits(TOps.FromDecimal(0.0000000000000000000000000001m));

    [Benchmark, BenchmarkCategory("conversion")]
    public UInt128 DecimalExtremes() => TOps.Bits(TOps.FromDecimal(decimal.MinValue));

    [Benchmark, BenchmarkCategory("conversion")]
    public UInt128 DecimalScales()
    {
        UInt128 hash = 0;
        foreach (decimal value in decimals)
            hash = unchecked(hash * 31 + TOps.Bits(TOps.FromDecimal(value)));
        return hash;
    }

    [Benchmark, BenchmarkCategory("conversion")]
    public UInt128 SmallFraction() => TOps.Bits(TOps.Fraction(17, 23, Policy));

    [Benchmark, BenchmarkCategory("conversion")]
    public UInt128 WideIntegerSigned() => TOps.Bits(TOps.FromInt128(Int128.MinValue));

    [Benchmark, BenchmarkCategory("conversion")]
    public UInt128 WideIntegerUnsigned() => TOps.Bits(TOps.FromUInt128(UInt128.MaxValue));

    [Benchmark, BenchmarkCategory("conversion")]
    public UInt128 SubnormalDouble() => TOps.Bits(TOps.FromDouble(double.Epsilon));

    [Benchmark, BenchmarkCategory("text")]
    public UInt128 ParseShortDecimal() => TOps.Bits(TOps.Parse("123.125", culture));

    [Benchmark, BenchmarkCategory("text")]
    public UInt128 ParseScientific() => TOps.Bits(TOps.Parse("125e-3", culture));

    [Benchmark, BenchmarkCategory("text")]
    public UInt128 ParseFrench() => TOps.Bits(TOps.Parse("1,25", french));

    [Benchmark, BenchmarkCategory("text")]
    public UInt128 ParsePromoted() => TOps.Bits(TOps.Parse(longText, culture));

    [Benchmark, BenchmarkCategory("text")]
    public UInt128 FormatRawSpan() => FormatStamp(third, "R");

    [Benchmark, BenchmarkCategory("text")]
    public UInt128 FormatGeneralSpan() => FormatStamp(third, "G");

    [Benchmark, BenchmarkCategory("text")]
    public UInt128 FormatFixedSpan() => FormatStamp(third, "F6");

    [Benchmark, BenchmarkCategory("text")]
    public UInt128 FormatWideSpan() => FormatStamp(wideA, "G");

    [Benchmark, BenchmarkCategory("json")]
    public UInt128 JsonReadWord() => TOps.Bits(JsonSerializer.Deserialize<T>(jsonWord));

    [Benchmark, BenchmarkCategory("json")]
    public UInt128 JsonReadNumber() => TOps.Bits(JsonSerializer.Deserialize<T>("0.1"u8));

    [Benchmark, BenchmarkCategory("json")]
    public UInt128 JsonWriteWord() => StampBytes(JsonSerializer.SerializeToUtf8Bytes(third));

    [Benchmark, BenchmarkCategory("checkpoint")]
    public UInt128 CompleteParseArithmeticFormat()
    {
        var parsed = TOps.Parse("12.5", culture);
        return FormatStamp(TOps.Divide(parsed, TOps.FromInt64(10), Policy), "F6");
    }

    [Benchmark, BenchmarkCategory("checkpoint")]
    public UInt128 CompleteJsonLifecycle()
    {
        var parsed = JsonSerializer.Deserialize<T>("0.25"u8);
        var result = TOps.Multiply(parsed, TOps.FromInt64(4), Policy);
        return (uint)JsonSerializer.SerializeToUtf8Bytes(result).Length;
    }

    [Benchmark, BenchmarkCategory("checkpoint")]
    public UInt128 CompleteJsonArray()
    {
        var values = JsonSerializer.Deserialize<T[]>(jsonArray)!;
        for (int i = 0; i < values.Length; i++)
            values[i] = TOps.Add(values[i], half, Policy);
        return StampBytes(JsonSerializer.SerializeToUtf8Bytes(values));
    }

    private UInt128 FormatStamp(T value, ReadOnlySpan<char> format)
    {
        Span<char> output = stackalloc char[256];
        if (!value.TryFormat(output, out int written, format, culture))
            throw new InvalidOperationException("Checkpoint format buffer.");
        return Stamp(output[..written]);
    }

    // Consume a fixed number of characters so long output does not
    // turn the format timing into a checksum benchmark.
    private static UInt128 Stamp(ReadOnlySpan<char> text) =>
        ((ulong)text.Length << 48) | ((ulong)text[0] << 32) | ((ulong)text[text.Length / 2] << 16) | text[^1];

    private static UInt128 StampBytes(ReadOnlySpan<byte> text)
    {
        UInt128 hash = 0;
        foreach (byte value in text) hash = unchecked(hash * 31 + value);
        return hash;
    }
}

[MemoryDiagnoser]
public class ColdDecimalIngress
{
    [Benchmark] public ulong DR64() => DRNumber64.FromDecimal(12.345m).Bits;
    [Benchmark] public UInt128 DR128() => DRNumber128.FromDecimal(12.345m).Bits;
}
