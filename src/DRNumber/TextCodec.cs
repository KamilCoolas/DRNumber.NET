using System.Globalization;
using System.Numerics;

namespace DRNumber;

internal static class TextCodec
{
    // Covers scaled decimals at both widths. Higher decimal orders are handled
    // without materializing a power of ten and without capping the input length.
    const int DecimalOrderBound = 5000;

    internal static bool TryReadFraction(ReadOnlySpan<char> text, IFormatProvider? provider,
        out BigInteger numerator, out BigInteger denominator)
    {
        text = text.Trim();
        if (text.Contains('\0'))
        {
            numerator = default;
            denominator = BigInteger.One;
            return false;
        }
        return TryReadFraction(text, text.IndexOf('/'), provider, out numerator, out denominator);
    }

    // The span is trimmed and has already been checked for embedded NULs.
    internal static bool TryReadFraction(ReadOnlySpan<char> text, int slash, IFormatProvider? provider,
        out BigInteger numerator, out BigInteger denominator)
    {
        numerator = default;
        denominator = BigInteger.One;
        if (slash >= 0)
            return BigInteger.TryParse(text[..slash], NumberStyles.Integer, provider, out numerator)
                && BigInteger.TryParse(text[(slash + 1)..], NumberStyles.Integer, provider, out denominator)
                && !denominator.IsZero;

        var info = NumberFormatInfo.GetInstance(provider);
        bool negative = ConsumeSign(ref text, info);
        ReadOnlySpan<char> separator = info.NumberDecimalSeparator;
        // The digits are needed as an integer to avoid rounding via decimal or double.
        Span<char> digits = text.Length <= 128 ? stackalloc char[128] : new char[text.Length];
        int i = 0, count = 0, fractional = 0, leading = 0;
        bool afterSeparator = false, nonzero = false;
        while (i < text.Length)
        {
            char ch = text[i];
            if (ch is >= '0' and <= '9')
            {
                if (!nonzero && ch == '0') leading++; else nonzero = true;
                digits[count++] = ch;
                if (afterSeparator) fractional++;
                i++;
            }
            else if (!afterSeparator && text[i..].StartsWith(separator, StringComparison.Ordinal))
            {
                afterSeparator = true;
                i += separator.Length;
            }
            else break;
        }
        if (count == 0) return false;

        long exponent = 0;
        if (i < text.Length)
        {
            if (text[i] is not ('e' or 'E')) return false;
            var suffix = text[(i + 1)..];
            bool negativeExponent = ConsumeSign(ref suffix, info);
            if (suffix.IsEmpty) return false;
            long cap = (long)text.Length + DecimalOrderBound + 2;
            foreach (char ch in suffix)
            {
                if (ch is < '0' or > '9') return false;
                exponent = Math.Min(cap, 10 * exponent + ch - '0');
            }
            if (negativeExponent) exponent = -exponent;
        }
        if (!nonzero) return true;

        long shift = exponent - fractional;
        long order = shift + count - leading - 1;
        if (order > DecimalOrderBound) throw new OverflowException("Value exceeds the DRNumber range.");
        // This nonzero fraction underflows in both formats; preserve exact-vs-rounded behavior.
        if (order < -DecimalOrderBound)
        {
            numerator = negative ? -BigInteger.One : BigInteger.One;
            denominator = BigInteger.Pow(10, DecimalOrderBound + 1);
            return true;
        }

        // Remove trailing zeros before building powers of ten.
        while (count > leading && digits[count - 1] == '0')
        {
            count--;
            shift++;
        }
        var significant = digits.Slice(leading, count - leading);
        // Keep short integral coefficients and powers in machine words.
        // The general parse retains the full coefficient and exact scale.
        if (significant.Length <= 19 && shift is >= -18 and <= 18 &&
            ulong.TryParse(significant, NumberStyles.None, CultureInfo.InvariantCulture, out ulong compact))
        {
            UInt128 magnitude = compact;
            if (shift > 0) magnitude *= Conversion.PowerOfTen((int)shift);
            if (shift < 0) denominator = (BigInteger)Conversion.PowerOfTen((int)-shift);
            numerator = negative ? -(BigInteger)magnitude : (BigInteger)magnitude;
            ResearchTrace.Mark("parse-compact");
            return true;
        }

        ResearchTrace.Mark("parse-big-integer");
        numerator = BigInteger.Parse(significant, NumberStyles.None, CultureInfo.InvariantCulture);
        if (negative) numerator = -numerator;
        if (shift >= 0) numerator *= BigInteger.Pow(10, checked((int)shift));
        else denominator = BigInteger.Pow(10, checked((int)-shift));
        return true;
    }

    internal static bool TryReadInt64Fraction(ReadOnlySpan<char> text, int slash, IFormatProvider? provider,
        out long numerator, out long denominator)
    {
        denominator = 0;
        return long.TryParse(text[..slash], NumberStyles.Integer, provider, out numerator) &&
            long.TryParse(text[(slash + 1)..], NumberStyles.Integer, provider, out denominator) &&
            denominator != 0;
    }

    static bool ConsumeSign(ref ReadOnlySpan<char> text, NumberFormatInfo info)
    {
        if (info.NegativeSign.Length > 0 && text.StartsWith(info.NegativeSign, StringComparison.Ordinal))
        {
            text = text[info.NegativeSign.Length..];
            return true;
        }
        if (info.PositiveSign.Length > 0 && text.StartsWith(info.PositiveSign, StringComparison.Ordinal))
            text = text[info.PositiveSign.Length..];
        return false;
    }

    internal static bool IsRaw(ReadOnlySpan<char> text) =>
        text.StartsWith("0x", StringComparison.OrdinalIgnoreCase);

    internal static bool TryFormatRaw<T>(T bits, Span<char> destination, out int written, int bytes)
        where T : ISpanFormattable
    {
        written = 0;
        if (destination.Length < 2 + 2 * bytes) return false;
        destination[0] = '0';
        destination[1] = 'x';
        bits.TryFormat(destination[2..], out int digits, bytes == 8 ? "X16" : "X32", CultureInfo.InvariantCulture);
        written = 2 + digits;
        return true;
    }

    // Null requests the arbitrary-precision formatter. False means the
    // requested format is supported but the destination is too short.
    internal static bool? TryFormatCompact(UInt128 n, ulong denominator, int scale, bool negative,
        Span<char> destination, out int written, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        written = 0;
        bool general = format.IsEmpty || format is "G" or "g";
        var info = NumberFormatInfo.GetInstance(provider);
        int places = 0;
        if (!general)
        {
            if (format[0] is not ('F' or 'f'))
                throw new FormatException("Supported formats are G, R and F0 through F99.");
            places = info.NumberDecimalDigits;
            if (format.Length > 1 &&
                (!int.TryParse(format[1..], NumberStyles.None, CultureInfo.InvariantCulture, out places) || places > 99))
                throw new FormatException("Fixed precision must be between 0 and 99.");
            if (places > 38) return null;
        }

        UInt128 d = denominator;
        if (n == 0)
            d = 1;
        else
        {
            BinaryQuotient.Normalize(ref n, ref d, ref scale);
            if (FixedWidth.Length(n) + Math.Max(0, scale) > 128 ||
                FixedWidth.Length(d) + Math.Max(0, -scale) > 128)
                return null;
            n <<= Math.Max(0, scale);
            d <<= Math.Max(0, -scale);
        }

        ReadOnlySpan<char> separator = default;
        UInt128 right = 0;
        int padding = 0;
        if (general)
        {
            if (d != 1)
                FixedWidth.Reduce(ref n, ref d);
            if (d != 1)
            {
                separator = "/";
                right = d;
            }
        }
        else
        {
            UInt128 power = Conversion.PowerOfTen(places);
            if (power != 1 && FixedWidth.Length(n) + FixedWidth.Length(power) > 128) return null;
            var (rounded, remainder) = UInt128.DivRem(n * power, d);
            UInt128 complement = d - remainder;
            if (remainder > complement || (remainder == complement && (rounded & 1) != 0))
                rounded++;
            negative &= rounded != 0;
            if (places > 0)
            {
                (n, right) = UInt128.DivRem(rounded, power);
                separator = info.NumberDecimalSeparator;
            }
            else
                n = rounded;
        }

        Span<char> leftDigits = stackalloc char[39];
        Span<char> rightDigits = stackalloc char[39];
        n.TryFormat(leftDigits, out int leftLength, default, CultureInfo.InvariantCulture);
        int rightLength = 0;
        if (!separator.IsEmpty)
        {
            right.TryFormat(rightDigits, out rightLength, default, CultureInfo.InvariantCulture);
            padding = Math.Max(0, places - rightLength);
        }
        ReadOnlySpan<char> sign = negative ? info.NegativeSign : default;
        long length = (long)sign.Length + leftLength + separator.Length + padding + rightLength;
        if (length > destination.Length) return false;
        sign.CopyTo(destination);
        int offset = sign.Length;
        leftDigits[..leftLength].CopyTo(destination[offset..]);
        offset += leftLength;
        separator.CopyTo(destination[offset..]);
        offset += separator.Length;
        destination.Slice(offset, padding).Fill('0');
        rightDigits[..rightLength].CopyTo(destination[(offset + padding)..]);
        written = (int)length;
        ResearchTrace.Mark("format-compact");
        return true;
    }

    internal static string FormatFraction((BigInteger N, BigInteger D) value,
        string? format, IFormatProvider? provider)
    {
        var (n, d) = value;
        if (string.IsNullOrEmpty(format) || format is "G" or "g")
            return d.IsOne ? n.ToString(provider) : string.Concat(n.ToString(provider), "/", d.ToString(provider));
        if (format[0] is not ('F' or 'f'))
            throw new FormatException("Supported formats are G, R and F0 through F99.");

        var info = NumberFormatInfo.GetInstance(provider);
        int places = info.NumberDecimalDigits;
        if (format.Length > 1 &&
            (!int.TryParse(format.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out places)
             || places > 99))
            throw new FormatException("Fixed precision must be between 0 and 99.");

        var scale = BigInteger.Pow(10, places);
        var rounded = Conversion.RoundEven(BigInteger.Abs(n) * scale, d);
        var whole = BigInteger.DivRem(rounded, scale, out var fraction);
        string signedWhole = (n.Sign < 0 && !rounded.IsZero ? info.NegativeSign : "") +
            whole.ToString(CultureInfo.InvariantCulture);
        return places == 0 ? signedWhole :
            signedWhole + info.NumberDecimalSeparator +
            fraction.ToString(CultureInfo.InvariantCulture).PadLeft(places, '0');
    }
}
