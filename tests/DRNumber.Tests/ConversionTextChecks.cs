using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using DRNumber;

static class ConversionTextChecks
{
    private static readonly Layout Narrow = new(51, 1023, 28, 6);
    private static readonly Layout Wide = new(111, 16383, 58, 10);

    internal static void Run()
    {
        var random = new Random(0x5002026);
        for (byte scale = 0; scale <= 28; scale++)
        {
            foreach (bool negative in new[] { false, true })
            {
                CheckDecimal(new decimal(0, 0, 0, negative, scale));
                CheckDecimal(new decimal(1, 0, 0, negative, scale));
                CheckDecimal(new decimal(12000, 0, 0, negative, scale));
                CheckDecimal(new decimal(-1, -1, -1, negative, scale));
                CheckDecimal(new decimal(random.Next(), random.Next(), random.Next(), negative, scale));
            }
        }

        foreach (UInt128 word in new[] { UInt128.Zero, UInt128.One, (UInt128.One << 52) + 1,
                     (UInt128.One << 111) - 1, (UInt128.One << 112) + 1, UInt128.MaxValue })
            CheckInteger((BigInteger)word, ((DRNumber64)word).Bits, ((DRNumber128)word).Bits);
        foreach (Int128 value in new[] { Int128.MinValue, Int128.MaxValue, (Int128)long.MinValue, (Int128)(-1) })
            CheckInteger((BigInteger)value, ((DRNumber64)value).Bits, ((DRNumber128)value).Bits);

        Require(DRNumber64.FromFraction(21, 63).Bits == Oracle.Nearest(1, 3, Narrow) &&
            DRNumber128.FromFraction(21, 63).Bits == Oracle.Nearest(1, 3, Wide), "reduce 21/63");

        ulong[] doubleWords =
        [
            0, 1, 2, 3, 5, 0x000FFFFFFFFFFFFF, 0x0010000000000001, 0x3FB999999999999A,
            0x3FB9999999999999, 0x3FEFFFFFFFFFFFFF, 0x7FEFFFFFFFFFFFFE, 0x7FEFFFFFFFFFFFFF
        ];
        foreach (ulong word in doubleWords)
        {
            CheckDouble(word);
            CheckDouble(word | (1UL << 63));
        }
        Span<byte> bytes = stackalloc byte[8];
        for (int i = 0; i < 128; i++)
        {
            random.NextBytes(bytes);
            ulong word = BinaryPrimitives.ReadUInt64LittleEndian(bytes);
            if (((word >> 52) & 2047) != 2047) CheckDouble(word);
        }
        Require(!DRNumber64.TryFromDoubleExact(double.NaN, out _) &&
            !DRNumber128.TryFromDoubleExact(double.PositiveInfinity, out _), "nonfinite sources");

        var numbers = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        numbers.NegativeSign = "−";
        numbers.PositiveSign = "＋";
        numbers.NumberDecimalSeparator = "٫";
        CheckText(" ＋001٫250e＋1 ", 25, 2, numbers);
        CheckText("0.1", 1, 10, CultureInfo.InvariantCulture);
        CheckText("−1٫25e−1", -1, 8, numbers);
        CheckText(" 20 / −60 ", -1, 3, numbers);
        CheckText("1" + new string('0', 180) + "e-180", 1, 1, CultureInfo.InvariantCulture);
        string longDigits = string.Concat(Enumerable.Repeat("1234567890", 10)) + "7";
        CheckText(longDigits + "e-101", BigInteger.Parse(longDigits, CultureInfo.InvariantCulture),
            BigInteger.Pow(10, 101), CultureInfo.InvariantCulture);
        foreach (string invalid in new[] { "1\0", ".", "1e", "1e+", "1/0", "1/2/3", "1,000", "1e99999999999999" })
            Require(!DRNumber64.TryParse(invalid, CultureInfo.InvariantCulture, out _) &&
                !DRNumber128.TryParse(invalid, CultureInfo.InvariantCulture, out _), $"malformed {invalid}");

        CheckFormat(DRNumber64.FromFraction(-1, 3), "G", "−1/3", numbers);
        CheckFormat(DRNumber128.FromFraction(-1, 3), "G", "−1/3", numbers);
        CheckFormat(DRNumber64.FromFraction(1, 8), "F2", "0٫12", numbers);
        CheckFormat(DRNumber128.FromFraction(3, 8), "F2", "0٫38", numbers);
        CheckFormat(DRNumber64.FromFraction(-1, 200), "F2", "0٫00", numbers);
        CheckFormat(DRNumber128.FromInt64(1), "F99", "1٫" + new string('0', 99), numbers);
        var big = BigInteger.One << 200;
        CheckFormat(DRNumber128.FromBigInteger(big), "G", big.ToString(CultureInfo.InvariantCulture), numbers);

        const ulong alias = 0x8000000020000006;
        var raw = DRNumber64.FromBits(alias);
        Require(JsonSerializer.Serialize(raw) == "\"0x8000000020000006\"", "JSON raw alias write");
        Require(JsonSerializer.Deserialize<DRNumber64>("\"\\u0030x8000000020000006\"").Bits == alias,
            "JSON escaped raw alias read");
        var dictionary = JsonSerializer.Deserialize<Dictionary<DRNumber64, int>>("{\"0x8000000020000006\":1}")!;
        Require(dictionary.Keys.Single().Bits == alias &&
            JsonSerializer.Serialize(dictionary) == "{\"0x8000000020000006\":1}", "JSON raw key");
        Require(JsonSerializer.Deserialize<DRNumber128>("0.1"u8).AsFraction() == (1, 10) &&
            JsonSerializer.Deserialize<DRNumber64>("\"1/3\""u8).AsFraction() == (1, 3), "JSON lexemes");
        byte[] invalidUtf8 = [34, 0xC0, 0xAF, 34];
        bool rejected = false;
        try { _ = JsonSerializer.Deserialize<DRNumber128>(invalidUtf8); }
        catch (Exception error) when (error is JsonException or InvalidOperationException) { rejected = true; }
        Require(rejected, "invalid UTF-8 rejected");
        Console.WriteLine("PASS 290 decimal encodings, integer and binary sources, independent text and JSON witnesses");
    }

    private static void CheckDecimal(decimal source)
    {
        var bits = decimal.GetBits(source);
        BigInteger n = (uint)bits[0] + ((BigInteger)(uint)bits[1] << 32) + ((BigInteger)(uint)bits[2] << 64);
        if (bits[3] < 0) n = -n;
        BigInteger d = BigInteger.Pow(10, (bits[3] >> 16) & 255);
        var expected = Oracle.Nearest(n, d, Narrow);
        var expectedWide = Oracle.Nearest(n, d, Wide);
        Require(DRNumber64.FromDecimal(source).Bits == expected, $"decimal64 {source}");
        Require(DRNumber128.FromDecimal(source).Bits == expectedWide, $"decimal128 {source}");
        bool exact = IsExact(n, d, expected, Narrow);
        bool exactWide = IsExact(n, d, expectedWide, Wide);
        Require(DRNumber64.TryFromDecimalExact(source, out var small) == exact &&
            small.Bits == (exact ? expected : 0), $"decimal64 exact {source}");
        Require(DRNumber128.TryFromDecimalExact(source, out var wide) == exactWide &&
            wide.Bits == (exactWide ? expectedWide : 0), $"decimal128 exact {source}");
    }

    private static void CheckInteger(BigInteger n, ulong word, UInt128 wide) =>
        Require(word == Oracle.Nearest(n, 1, Narrow) && wide == Oracle.Nearest(n, 1, Wide), $"integer {n}");

    private static void CheckDouble(ulong word)
    {
        int field = (int)((word >> 52) & 2047);
        BigInteger n = word & ((1UL << 52) - 1);
        if (field != 0) n += BigInteger.One << 52;
        if ((word >> 63) != 0) n = -n;
        int scale = Math.Max(field, 1) - 1075;
        n <<= Math.Max(scale, 0);
        BigInteger d = BigInteger.One << Math.Max(-scale, 0);
        double value = BitConverter.UInt64BitsToDouble(word);
        var overflow = (BigInteger.One << 1024) - (BigInteger.One << 971);
        bool overflows = BigInteger.Abs(n) >= overflow * d;
        Require(DRNumber128.TryFromDoubleExact(value, out var wide) &&
            wide.Bits == Oracle.Nearest(n, d, Wide), $"double128 {word:X}");
        if (overflows)
        {
            bool overflowed = false;
            try { _ = DRNumber64.FromDouble(value); }
            catch (OverflowException) { overflowed = true; }
            Require(overflowed, $"double64 overflow {word:X}");
            return;
        }

        var expected = Oracle.Nearest(n, d, Narrow);
        Require(DRNumber64.FromDouble(value).Bits == expected, $"double64 {word:X}");
        bool exact = IsExact(n, d, expected, Narrow);
        Require(DRNumber64.TryFromDoubleExact(value, out var small) == exact &&
            small.Bits == (exact ? expected : 0), $"double64 exact {word:X}");
    }

    private static void CheckText(string text, BigInteger n, BigInteger d, IFormatProvider provider)
    {
        var expected = Oracle.Nearest(n, d, Narrow);
        var expectedWide = Oracle.Nearest(n, d, Wide);
        Require(DRNumber64.TryParse(text.AsSpan(), provider, out var small) && small.Bits == expected, $"parse64 {text}");
        Require(DRNumber128.TryParse(text.AsSpan(), provider, out var wide) && wide.Bits == expectedWide, $"parse128 {text}");
        bool exact = IsExact(n, d, expected, Narrow);
        bool exactWide = IsExact(n, d, expectedWide, Wide);
        Require(DRNumber64.TryParseExact(text.AsSpan(), provider, out small) == exact &&
            small.Bits == (exact ? expected : 0), $"parse64 exact {text}");
        Require(DRNumber128.TryParseExact(text.AsSpan(), provider, out wide) == exactWide &&
            wide.Bits == (exactWide ? expectedWide : 0), $"parse128 exact {text}");
    }

    private static bool IsExact(BigInteger n, BigInteger d, UInt128 word, Layout format)
    {
        var (actual, denominator) = DivisionChecks.Decode(word, format);
        return actual * d == n * denominator;
    }

    private static void CheckFormat<T>(T value, string format, string expected, IFormatProvider provider)
        where T : ISpanFormattable
    {
        var buffer = Enumerable.Repeat('_', expected.Length + 1).ToArray();
        Require(!value.TryFormat(Span<char>.Empty, out int empty, format, provider) && empty == 0,
            $"empty buffer {format}");
        Require(!value.TryFormat(buffer.AsSpan(0, expected.Length - 1), out int shortCount, format, provider) &&
            shortCount == 0 && buffer.All(c => c == '_'), $"short buffer {format}");
        Require(value.TryFormat(buffer.AsSpan(0, expected.Length), out int length, format, provider) &&
            length == expected.Length && buffer.AsSpan(0, length).SequenceEqual(expected) &&
            buffer[^1] == '_', $"format {format} expected {expected}");
        Require(value.TryFormat(buffer, out int more, format, provider) && more == length && buffer[^1] == '_',
            $"large buffer {format}");
    }

    private static void Require(bool good, string description)
    {
        if (!good) throw new InvalidOperationException(description);
    }
}
