using System.Globalization;

namespace DRNumber;

public readonly partial struct DRNumber128
{
    /// <summary>Parses text using the specified styles and culture.</summary>
    public static DRNumber128 Parse(string s, NumberStyles style, IFormatProvider? provider = null)
    {
        GenericMathText.ValidateStyle(style);
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), style, provider);
    }

    /// <summary>Parses text using the specified styles and culture.</summary>
    public static DRNumber128 Parse(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider = null)
    {
        GenericMathText.ValidateStyle(style);
        return GenericMathText.TryReadStyledFraction(s, style, provider, out var n, out var d)
            ? FromFraction(n, d) : throw new FormatException("Invalid DRNumber value.");
    }

    /// <summary>Attempts to parse text using the specified styles and culture.</summary>
    public static bool TryParse(string? s, NumberStyles style, IFormatProvider? provider, out DRNumber128 result) =>
        TryParse(s.AsSpan(), style, provider, out result);

    /// <summary>Attempts to parse text using the specified styles and culture.</summary>
    public static bool TryParse(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider, out DRNumber128 result)
    {
        GenericMathText.ValidateStyle(style);
        result = default;
        try
        {
            if (!GenericMathText.TryReadStyledFraction(s, style, provider, out var n, out var d)) return false;
            result = FromFraction(n, d);
            return true;
        }
        catch (OverflowException) { return false; }
    }

    /// <summary>Parses UTF-8 text.</summary>
    public static DRNumber128 Parse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider = null)
    {
        Span<char> chars = utf8Text.Length <= 128 ? stackalloc char[128] : new char[utf8Text.Length];
        if (!GenericMathText.TryDecode(utf8Text, chars, out int length))
            throw new FormatException("Invalid UTF-8.");
        return Parse(chars[..length], provider);
    }

    /// <summary>Attempts to parse UTF-8 text.</summary>
    public static bool TryParse(ReadOnlySpan<byte> utf8Text, out DRNumber128 result) =>
        TryParse(utf8Text, null, out result);

    /// <summary>Attempts to parse UTF-8 text without numerical rounding.</summary>
    public static bool TryParseExact(ReadOnlySpan<byte> utf8Text, out DRNumber128 result) =>
        TryParseExact(utf8Text, null, out result);

    /// <summary>Attempts to parse UTF-8 text without numerical rounding.</summary>
    public static bool TryParseExact(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider, out DRNumber128 result)
    {
        Span<char> chars = utf8Text.Length <= 128 ? stackalloc char[128] : new char[utf8Text.Length];
        result = default;
        return GenericMathText.TryDecode(utf8Text, chars, out int length) &&
            TryParseExact(chars[..length], provider, out result);
    }

    /// <summary>Attempts to parse UTF-8 text.</summary>
    public static bool TryParse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider, out DRNumber128 result)
    {
        Span<char> chars = utf8Text.Length <= 128 ? stackalloc char[128] : new char[utf8Text.Length];
        result = default;
        return GenericMathText.TryDecode(utf8Text, chars, out int length) &&
            TryParse(chars[..length], provider, out result);
    }

    /// <summary>Parses UTF-8 text using the specified styles and culture.</summary>
    public static DRNumber128 Parse(ReadOnlySpan<byte> utf8Text, NumberStyles style, IFormatProvider? provider = null)
    {
        GenericMathText.ValidateStyle(style);
        Span<char> chars = utf8Text.Length <= 128 ? stackalloc char[128] : new char[utf8Text.Length];
        if (!GenericMathText.TryDecode(utf8Text, chars, out int length))
            throw new FormatException("Invalid UTF-8.");
        return Parse(chars[..length], style, provider);
    }

    /// <summary>Attempts to parse UTF-8 text using the specified styles and culture.</summary>
    public static bool TryParse(ReadOnlySpan<byte> utf8Text, NumberStyles style, IFormatProvider? provider,
        out DRNumber128 result)
    {
        GenericMathText.ValidateStyle(style);
        Span<char> chars = utf8Text.Length <= 128 ? stackalloc char[128] : new char[utf8Text.Length];
        result = default;
        return GenericMathText.TryDecode(utf8Text, chars, out int length) &&
            TryParse(chars[..length], style, provider, out result);
    }

    /// <summary>Formats the value into the destination and returns false if the buffer is too short.</summary>
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten,
        ReadOnlySpan<char> format = default, IFormatProvider? provider = null) =>
        format is "R" or "r" ? GenericMathText.TryFormatRaw(Bits, utf8Destination, out bytesWritten, ByteSize) :
        GenericMathText.TryFormat(this, utf8Destination, out bytesWritten, format, provider);
}
