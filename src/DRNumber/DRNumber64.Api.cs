using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;

namespace DRNumber;

/// <summary>Represents an immutable finite real number with binary and scaled rational encodings.</summary>
public readonly partial struct DRNumber64 : ISpanParsable<DRNumber64>, ISpanFormattable,
    IComparisonOperators<DRNumber64, DRNumber64, bool>, IUnaryPlusOperators<DRNumber64, DRNumber64>,
    IUnaryNegationOperators<DRNumber64, DRNumber64>, IAdditiveIdentity<DRNumber64, DRNumber64>,
    IMultiplicativeIdentity<DRNumber64, DRNumber64>
{
    /// <summary>Gets the number of bytes in the binary payload.</summary>
    public const int ByteSize = 8;
    /// <summary>Gets the canonical zero.</summary>
    public static DRNumber64 Zero => default;
    /// <summary>Gets the number one.</summary>
    public static DRNumber64 One => new(1023UL << 51);
    /// <summary>Gets the canonical zero.</summary>
    public static DRNumber64 AdditiveIdentity => Zero;
    /// <summary>Gets the number one.</summary>
    public static DRNumber64 MultiplicativeIdentity => One;
    /// <summary>Returns the unchanged value.</summary>
    public static DRNumber64 operator +(DRNumber64 value) => value;
    /// <summary>Returns the additive inverse.</summary>
    public static DRNumber64 operator -(DRNumber64 value) => FromValidBits(value.Bits ^ Sign);

    /// <summary>Parses text.</summary>
    public static DRNumber64 Parse(string s, IFormatProvider? provider = null)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <summary>Parses text.</summary>
    public static DRNumber64 Parse(ReadOnlySpan<char> s, IFormatProvider? provider = null) =>
        Read(s, provider, false, out var value) ? value : throw new FormatException("Invalid DRNumber value.");

    /// <summary>Attempts to parse text.</summary>
    public static bool TryParse(string? s, out DRNumber64 result) => TryParse(s.AsSpan(), null, out result);
    /// <summary>Attempts to parse text.</summary>
    public static bool TryParse(string? s, IFormatProvider? provider, out DRNumber64 result) =>
        TryParse(s.AsSpan(), provider, out result);
    /// <summary>Attempts to parse text.</summary>
    public static bool TryParse(ReadOnlySpan<char> s, out DRNumber64 result) => TryParse(s, null, out result);
    /// <summary>Attempts to parse text.</summary>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out DRNumber64 result) =>
        TryRead(s, provider, false, out result);

    /// <summary>Attempts to parse text without numerical rounding.</summary>
    public static bool TryParseExact(ReadOnlySpan<char> s, out DRNumber64 result) => TryParseExact(s, null, out result);
    /// <summary>Attempts to parse text without numerical rounding.</summary>
    public static bool TryParseExact(ReadOnlySpan<char> s, IFormatProvider? provider, out DRNumber64 result) =>
        TryRead(s, provider, true, out result);

    static bool TryRead(ReadOnlySpan<char> s, IFormatProvider? provider, bool exact, out DRNumber64 result)
    {
        try { return Read(s, provider, exact, out result); }
        catch (OverflowException) { result = default; return false; }
    }

    static bool Read(ReadOnlySpan<char> s, IFormatProvider? provider, bool exact, out DRNumber64 result)
    {
        result = default;
        s = s.Trim();
        if (TextCodec.IsRaw(s))
        {
            if (s.Length != 2 + 2 * ByteSize ||
                !ulong.TryParse(s[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var bits))
                return false;
            return TryDecodeBits(bits, out result);
        }
        if (s.Contains('\0')) return false;
        int slash = s.IndexOf('/');
        if (slash >= 0 && !Baseline &&
            TextCodec.TryReadInt64Fraction(s, slash, provider, out long numerator, out long denominator))
        {
            if (exact) return TryFromFractionExact(numerator, denominator, out result);
            result = FromFraction(numerator, denominator);
            return true;
        }

        if (!TextCodec.TryReadFraction(s, slash, provider, out var n, out var d)) return false;
        if (exact) return TryFromFractionExact(n, d, out result);
        result = FromFraction(n, d);
        return true;
    }

    /// <summary>Formats the value as text using the requested format and culture when supplied.</summary>
    public override string ToString() => ToString(null, null);
    /// <summary>Formats the value as text using the requested format and culture when supplied.</summary>
    public string ToString(string? format) => ToString(format, null);
    /// <summary>Formats the value as text using the requested format and culture when supplied.</summary>
    public string ToString(string? format, IFormatProvider? provider) =>
        format is "R" or "r" ? "0x" + Bits.ToString("X16", CultureInfo.InvariantCulture) :
        TextCodec.FormatFraction(AsFraction(), format, provider);

    /// <summary>Formats the value into the destination and returns false if the buffer is too short.</summary>
    public bool TryFormat(Span<char> destination, out int charsWritten,
        ReadOnlySpan<char> format = default, IFormatProvider? provider = null)
    {
        if (format is "R" or "r")
            return TextCodec.TryFormatRaw(Bits, destination, out charsWritten, ByteSize);

        Parts(out bool negative, out var numerator, out ulong denominator, out int scale);
        var compact = TextCodec.TryFormatCompact(numerator, denominator, scale, negative,
            destination, out charsWritten, format, provider);
        if (compact.HasValue) return compact.Value;

        ResearchTrace.Mark("format-big-integer");
        string text = ToString(format.IsEmpty ? null : new string(format), provider);
        bool success = text.AsSpan().TryCopyTo(destination);
        charsWritten = success ? text.Length : 0;
        return success;
    }

    /// <summary>Writes the stored word in big-endian order if the destination has room.</summary>
    public bool TryWriteBytes(Span<byte> destination)
    {
        if (destination.Length < ByteSize) return false;
        BinaryPrimitives.WriteUInt64BigEndian(destination, Bits);
        return true;
    }

    /// <summary>Decodes one complete big-endian payload and returns false for invalid lengths or encodings.</summary>
    public static bool TryReadBytes(ReadOnlySpan<byte> source, out DRNumber64 result)
    {
        result = default;
        return source.Length == ByteSize &&
            TryDecodeBits(BinaryPrimitives.ReadUInt64BigEndian(source), out result);
    }

    /// <summary>Converts the exact Int64 source value using BestFraction.</summary>
    public static DRNumber64 FromInt64(long value) => FromFraction(value, 1);
    /// <summary>Converts the exact UInt64 source value using BestFraction.</summary>
    public static DRNumber64 FromUInt64(ulong value) => EncodeInteger(value, false);
    static DRNumber64 EncodeInteger(UInt128 value, bool negative)
    {
        if (value == 0) return default;
        if (Baseline) return FromBigInteger(negative ? -(BigInteger)value : (BigInteger)value);
        return EncodeReduced(value, UInt128.One, negative ? Sign : 0, false);
    }

    /// <summary>Converts the exact BigInteger source value using BestFraction.</summary>
    public static DRNumber64 FromBigInteger(BigInteger value) => FromFraction(value, BigInteger.One);

    /// <summary>Converts the exact Decimal source value using BestFraction.</summary>
    public static DRNumber64 FromDecimal(decimal value)
    {
        if (!Baseline)
        {
            Conversion.DecimalFraction(value, out var numerator, out var denominator, out bool negative);
            ResearchTrace.Mark("decimal-fixed");
            return numerator == 0 ? default : EncodeReduced(numerator, denominator, negative ? Sign : 0, false);
        }
        var (n, d) = Conversion.FromDecimal(value);
        return FromFraction(n, d);
    }

    /// <summary>Attempts to represent the exact Decimal source value without rounding.</summary>
    public static bool TryFromDecimalExact(decimal value, out DRNumber64 result)
    {
        if (!Baseline)
        {
            Conversion.DecimalFraction(value, out var numerator, out var denominator, out bool negative);
            result = default;
            return numerator == 0 || TryExact128(numerator, denominator, negative ? Sign : 0, out result);
        }
        var (n, d) = Conversion.FromDecimal(value);
        return TryFromFractionExact(n, d, out result);
    }

    /// <summary>Attempts to represent the exact Double source value without rounding.</summary>
    public static bool TryFromDoubleExact(double value, out DRNumber64 result)
    {
        result = default;
        if (!double.IsFinite(value)) return false;
        if (!Baseline)
        {
            ulong source = BitConverter.DoubleToUInt64Bits(value);
            if ((source & 1) != 0) return false;
            result = FromValidBits(source >> 1);
            return true;
        }
        var (n, d) = Conversion.FromDouble(value);
        return TryFromFractionExact(n, d, out result);
    }

    /// <summary>Converts the exact Single source value using BestFraction.</summary>
    public static DRNumber64 FromSingle(float value) => FromDouble(value);
    /// <summary>Converts the exact Half source value using BestFraction.</summary>
    public static DRNumber64 FromHalf(Half value) => FromDouble((double)value);

    /// <summary>Converts the exact DRNumber128 source value using BestFraction.</summary>
    public static DRNumber64 FromDRNumber128(DRNumber128 value)
    {
        var (n, d) = value.AsFraction();
        return FromFraction(n, d);
    }

    /// <summary>Truncates the exact value toward zero to an arbitrary-precision integer.</summary>
    public BigInteger ToBigInteger()
    {
        var (n, d) = AsFraction();
        return n / d;
    }

    /// <summary>Truncates the exact value toward zero and throws if the integer is outside Int64 range.</summary>
    public long ToInt64() => (long)ToBigInteger();
    /// <summary>Truncates the exact value toward zero and throws if the integer is outside UInt64 range.</summary>
    public ulong ToUInt64() => (ulong)ToBigInteger();
    /// <summary>Rounds to the closest decimal and throws on overflow.</summary>
    public decimal ToDecimal() => Conversion.ToDecimal(AsFraction());
    /// <summary>Converts to the closest binary32 value using nearest-even rounding.</summary>
    public float ToSingle() => BitConverter.UInt32BitsToSingle((uint)Conversion.ToBinary(AsFraction(), 8, 23));
    /// <summary>Converts to the closest binary16 value using nearest-even rounding.</summary>
    public Half ToHalf() => BitConverter.UInt16BitsToHalf((ushort)Conversion.ToBinary(AsFraction(), 5, 10));

    /// <summary>Attempts to convert the value to Int64 without rounding or overflow.</summary>
    public bool TryToInt64Exact(out long result)
    {
        result = default;
        var (n, d) = AsFraction();
        if (!d.IsOne || n < long.MinValue || n > long.MaxValue) return false;
        result = (long)n;
        return true;
    }

    /// <summary>Attempts to convert the value to UInt64 without rounding or overflow.</summary>
    public bool TryToUInt64Exact(out ulong result)
    {
        result = default;
        var (n, d) = AsFraction();
        if (!d.IsOne || n.Sign < 0 || n > ulong.MaxValue) return false;
        result = (ulong)n;
        return true;
    }

    /// <summary>Attempts to convert the value to Decimal without rounding or overflow.</summary>
    public bool TryToDecimalExact(out decimal result)
    {
        result = default;
        var source = AsFraction();
        decimal candidate;
        try { candidate = Conversion.ToDecimal(source); }
        catch (OverflowException) { return false; }
        var (n, d) = Conversion.FromDecimal(candidate);
        if (n * source.D != d * source.N) return false;
        result = candidate;
        return true;
    }

    /// <summary>Converts a sbyte value using the conversion policy for that source type.</summary>
    public static explicit operator DRNumber64(sbyte value) => FromInt64(value);
    /// <summary>Converts a byte value using the conversion policy for that source type.</summary>
    public static explicit operator DRNumber64(byte value) => FromInt64(value);
    /// <summary>Converts a short value using the conversion policy for that source type.</summary>
    public static explicit operator DRNumber64(short value) => FromInt64(value);
    /// <summary>Converts a ushort value using the conversion policy for that source type.</summary>
    public static explicit operator DRNumber64(ushort value) => FromInt64(value);
    /// <summary>Converts a char value using the conversion policy for that source type.</summary>
    public static explicit operator DRNumber64(char value) => FromInt64(value);
    /// <summary>Converts a int value using the conversion policy for that source type.</summary>
    public static explicit operator DRNumber64(int value) => FromInt64(value);
    /// <summary>Converts a uint value using the conversion policy for that source type.</summary>
    public static explicit operator DRNumber64(uint value) => FromInt64(value);
    /// <summary>Converts a long value using the conversion policy for that source type.</summary>
    public static explicit operator DRNumber64(long value) => FromInt64(value);
    /// <summary>Converts a ulong value using the conversion policy for that source type.</summary>
    public static explicit operator DRNumber64(ulong value) => FromUInt64(value);
    /// <summary>Converts a nint value using the conversion policy for that source type.</summary>
    public static explicit operator DRNumber64(nint value) => FromInt64(value);
    /// <summary>Converts a nuint value using the conversion policy for that source type.</summary>
    public static explicit operator DRNumber64(nuint value) => FromUInt64(value);
    /// <summary>Converts a Int128 value using the conversion policy for that source type.</summary>
    public static explicit operator DRNumber64(Int128 value) =>
        EncodeInteger(value < 0 ? unchecked(UInt128.Zero - (UInt128)value) : (UInt128)value, value < 0);
    /// <summary>Converts a UInt128 value using the conversion policy for that source type.</summary>
    public static explicit operator DRNumber64(UInt128 value) => EncodeInteger(value, false);
    /// <summary>Converts a BigInteger value using the conversion policy for that source type.</summary>
    public static explicit operator DRNumber64(BigInteger value) => FromBigInteger(value);
    /// <summary>Converts a decimal value using the conversion policy for that source type.</summary>
    public static explicit operator DRNumber64(decimal value) => FromDecimal(value);
    /// <summary>Converts a double value using the conversion policy for that source type.</summary>
    public static explicit operator DRNumber64(double value) => FromDouble(value);
    /// <summary>Converts a float value using the conversion policy for that source type.</summary>
    public static explicit operator DRNumber64(float value) => FromSingle(value);
    /// <summary>Converts a Half value using the conversion policy for that source type.</summary>
    public static explicit operator DRNumber64(Half value) => FromHalf(value);
    /// <summary>Converts a DRNumber128 value using the conversion policy for that source type.</summary>
    public static explicit operator DRNumber64(DRNumber128 value) => FromDRNumber128(value);
    /// <summary>Converts the value to sbyte using the conversion policy for that destination type.</summary>
    public static explicit operator sbyte(DRNumber64 value) => (sbyte)value.ToBigInteger();
    /// <summary>Converts the value to byte using the conversion policy for that destination type.</summary>
    public static explicit operator byte(DRNumber64 value) => (byte)value.ToBigInteger();
    /// <summary>Converts the value to short using the conversion policy for that destination type.</summary>
    public static explicit operator short(DRNumber64 value) => (short)value.ToBigInteger();
    /// <summary>Converts the value to ushort using the conversion policy for that destination type.</summary>
    public static explicit operator ushort(DRNumber64 value) => (ushort)value.ToBigInteger();
    /// <summary>Converts the value to int using the conversion policy for that destination type.</summary>
    public static explicit operator int(DRNumber64 value) => (int)value.ToBigInteger();
    /// <summary>Converts the value to uint using the conversion policy for that destination type.</summary>
    public static explicit operator uint(DRNumber64 value) => (uint)value.ToBigInteger();
    /// <summary>Converts the value to char using the conversion policy for that destination type.</summary>
    public static explicit operator char(DRNumber64 value) => (char)(ushort)value.ToBigInteger();
    /// <summary>Converts the value to long using the conversion policy for that destination type.</summary>
    public static explicit operator long(DRNumber64 value) => value.ToInt64();
    /// <summary>Converts the value to ulong using the conversion policy for that destination type.</summary>
    public static explicit operator ulong(DRNumber64 value) => value.ToUInt64();
    /// <summary>Converts the value to nint using the conversion policy for that destination type.</summary>
    public static explicit operator nint(DRNumber64 value) => checked((nint)value.ToInt64());
    /// <summary>Converts the value to nuint using the conversion policy for that destination type.</summary>
    public static explicit operator nuint(DRNumber64 value) => checked((nuint)value.ToUInt64());
    /// <summary>Converts the value to Int128 using the conversion policy for that destination type.</summary>
    public static explicit operator Int128(DRNumber64 value) => (Int128)value.ToBigInteger();
    /// <summary>Converts the value to UInt128 using the conversion policy for that destination type.</summary>
    public static explicit operator UInt128(DRNumber64 value) => (UInt128)value.ToBigInteger();
    /// <summary>Converts the value to BigInteger using the conversion policy for that destination type.</summary>
    public static explicit operator BigInteger(DRNumber64 value) => value.ToBigInteger();
    /// <summary>Converts the value to decimal using the conversion policy for that destination type.</summary>
    public static explicit operator decimal(DRNumber64 value) => value.ToDecimal();
    /// <summary>Converts the value to double using the conversion policy for that destination type.</summary>
    public static explicit operator double(DRNumber64 value) => value.ToDouble();
    /// <summary>Converts the value to float using the conversion policy for that destination type.</summary>
    public static explicit operator float(DRNumber64 value) => value.ToSingle();
    /// <summary>Converts the value to Half using the conversion policy for that destination type.</summary>
    public static explicit operator Half(DRNumber64 value) => value.ToHalf();

    /// <summary>Attempts to represent the exact DRNumber128 source value without rounding.</summary>
    public static bool TryFromDRNumber128Exact(DRNumber128 value, out DRNumber64 result)
    {
        var (n, d) = value.AsFraction();
        return TryFromFractionExact(n, d, out result);
    }
}
