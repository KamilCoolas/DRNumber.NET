using System.Buffers;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Unicode;

namespace DRNumber;

internal static class GenericMathText
{
    const NumberStyles SupportedStyles =
        NumberStyles.Integer | NumberStyles.AllowTrailingSign | NumberStyles.AllowDecimalPoint |
        NumberStyles.AllowThousands | NumberStyles.AllowExponent;

    internal static void ValidateStyle(NumberStyles style)
    {
        if ((style & ~SupportedStyles) != 0)
            throw new ArgumentException("Only decimal number styles are supported.", nameof(style));
    }

    internal static bool TryReadStyledFraction(ReadOnlySpan<char> text, NumberStyles style,
        IFormatProvider? provider, out BigInteger numerator, out BigInteger denominator)
    {
        numerator = default;
        denominator = BigInteger.One;
        if (text.Contains('\0')) return false;
        if ((style & NumberStyles.AllowLeadingWhite) != 0) text = text.TrimStart();
        if ((style & NumberStyles.AllowTrailingWhite) != 0) text = text.TrimEnd();

        var info = NumberFormatInfo.GetInstance(provider);
        bool hasSign = false, negative = false;
        if ((style & NumberStyles.AllowLeadingSign) != 0)
            hasSign = ReadSign(ref text, info, false, out negative);

        // Normalize the permitted culture-specific tokens for the exact decimal codec.
        Span<char> normalized = text.Length <= 128 ? stackalloc char[130] : new char[text.Length + 2];
        int written = 1;
        bool hasDigit = false, hasPoint = false;
        while (!text.IsEmpty)
        {
            if (text[0] is >= '0' and <= '9')
            {
                normalized[written++] = text[0];
                text = text[1..];
                hasDigit = true;
            }
            else if (!hasPoint && (style & NumberStyles.AllowDecimalPoint) != 0 &&
                Consume(ref text, info.NumberDecimalSeparator))
            {
                normalized[written++] = '.';
                hasPoint = true;
            }
            else if (!hasPoint && hasDigit && (style & NumberStyles.AllowThousands) != 0 &&
                Consume(ref text, info.NumberGroupSeparator))
            {
                // .NET permits variable group sizes and repeated group separators.
            }
            else break;
        }

        if (!hasDigit) return false;
        if ((style & NumberStyles.AllowExponent) != 0 && !text.IsEmpty && text[0] is 'e' or 'E')
        {
            normalized[written++] = 'e';
            text = text[1..];
            if (ReadSign(ref text, info, false, out bool negativeExponent) && negativeExponent)
                normalized[written++] = '-';
            int exponentStart = written;
            while (!text.IsEmpty && text[0] is >= '0' and <= '9')
            {
                normalized[written++] = text[0];
                text = text[1..];
            }
            if (written == exponentStart) return false;
        }

        if (!hasSign && (style & NumberStyles.AllowTrailingSign) != 0)
            ReadSign(ref text, info, true, out negative);
        if (!text.IsEmpty) return false;

        normalized[0] = '-';
        return TextCodec.TryReadFraction(normalized[(negative ? 0 : 1)..written],
            CultureInfo.InvariantCulture, out numerator, out denominator);
    }

    static bool ReadSign(ref ReadOnlySpan<char> text, NumberFormatInfo info, bool trailing, out bool negative)
    {
        negative = trailing ? ConsumeEnd(ref text, info.NegativeSign) : Consume(ref text, info.NegativeSign);
        return negative || (trailing ? ConsumeEnd(ref text, info.PositiveSign) : Consume(ref text, info.PositiveSign));
    }

    static bool Consume(ref ReadOnlySpan<char> text, string token)
    {
        if (token.Length == 0 || !text.StartsWith(token, StringComparison.Ordinal)) return false;
        text = text[token.Length..];
        return true;
    }

    static bool ConsumeEnd(ref ReadOnlySpan<char> text, string token)
    {
        if (token.Length == 0 || !text.EndsWith(token, StringComparison.Ordinal)) return false;
        text = text[..^token.Length];
        return true;
    }

    internal static bool TryDecode(ReadOnlySpan<byte> source, Span<char> destination, out int charsWritten) =>
        Utf8.ToUtf16(source, destination, out _, out charsWritten, replaceInvalidSequences: false) == OperationStatus.Done;

    internal static bool TryFormat<T>(T value, Span<byte> destination, out int written,
        ReadOnlySpan<char> format, IFormatProvider? provider) where T : ISpanFormattable
    {
        Span<char> scratch = stackalloc char[128];
        if (value.TryFormat(scratch, out int charsWritten, format, provider))
            return TryEncode(scratch[..charsWritten], destination, out written);
        return TryEncode(value.ToString(format.IsEmpty ? null : new string(format), provider),
            destination, out written);
    }

    static bool TryEncode(ReadOnlySpan<char> source, Span<byte> destination, out int written)
    {
        int length = Encoding.UTF8.GetByteCount(source);
        if (length > destination.Length)
        {
            written = 0;
            return false;
        }

        written = Encoding.UTF8.GetBytes(source, destination);
        return true;
    }

    internal static bool TryFormatRaw(UInt128 bits, Span<byte> destination, out int written, int bytes)
    {
        written = 0;
        if (destination.Length < 2 + 2 * bytes) return false;
        destination[0] = (byte)'0';
        destination[1] = (byte)'x';
        bits.TryFormat(destination[2..], out int digits, bytes == 8 ? "X16" : "X32", CultureInfo.InvariantCulture);
        written = 2 + digits;
        return true;
    }
}
