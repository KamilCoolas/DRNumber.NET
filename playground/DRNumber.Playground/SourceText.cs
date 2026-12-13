using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using DRNumber.Examples;

namespace DRNumber.Playground;

internal static partial class SourceText
{
    internal const int MaximumLength = 192;
    internal const int MaximumListLength = 16;
    internal const int MaximumBatchText = MaximumListLength * (MaximumLength + 1);
    private const int MaxDigits = 80;
    private const int MaxBinaryExponent = 16600;
    private const int MaxDecimalExponent = 1500;

    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    [GeneratedRegex(@"^(?<sign>[+-]?)(?<whole>[0-9]*)(?:\.(?<part>[0-9]*))?(?:[eE](?<exp>[+-]?[0-9]{1,5}))?$",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex DecimalGrammar();

    internal static Fraction Parse(string text, string kind = "exact")
    {
        if (text.Length > MaximumLength) throw new FormatException("Each value can contain at most 192 characters.");
        text = text.Trim();

        if (kind == "binary64")
        {
            ValidateDecimal(text);
            if (!double.TryParse(text, NumberStyles.Float, Culture, out double value) || !double.IsFinite(value))
                throw new FormatException("Enter a finite binary64 decimal or scientific literal.");
            return Fraction.FromDouble(value);
        }

        if (kind == "decimal")
        {
            ValidateDecimal(text);
            if (!decimal.TryParse(text, NumberStyles.Float, Culture, out decimal value))
                throw new FormatException("Enter a finite System.Decimal literal.");
            return Fraction.FromDecimal(value);
        }

        var scaleFields = text.Split('@', StringSplitOptions.TrimEntries);
        if (scaleFields.Length > 2) throw new FormatException("Use one @ before a binary scale.");
        if (scaleFields.Length == 1 && text.StartsWith("2^", StringComparison.Ordinal))
            return Fraction.Scaled(1, 1, Exponent(text[2..], MaxBinaryExponent));

        var ratio = scaleFields[0].Split('/', StringSplitOptions.TrimEntries);
        if (ratio.Length > 2) throw new FormatException("Enter one numerator and one denominator.");
        Fraction valueExact = ratio.Length == 2 ? new Fraction(Integer(ratio[0]), Integer(ratio[1])) : ParseDecimal(ratio[0]);
        return scaleFields.Length == 1 ? valueExact :
            Fraction.Scaled(valueExact.N, valueExact.D, Exponent(scaleFields[1], MaxBinaryExponent));
    }

    private static (Match Match, int Exponent) ValidateDecimal(string text)
    {
        var match = DecimalGrammar().Match(text);
        if (!match.Success) throw new FormatException("Enter an integer, fraction, decimal, scientific value or scaled fraction.");
        int length = match.Groups["whole"].Length + match.Groups["part"].Length;
        if (length == 0 || length > MaxDigits)
            throw new FormatException("Use a significand with one to 80 digits.");
        int exponent = match.Groups["exp"].Success ? Exponent(match.Groups["exp"].Value, MaxDecimalExponent) : 0;
        return (match, exponent);
    }

    private static Fraction ParseDecimal(string text)
    {
        var (match, exp) = ValidateDecimal(text);
        var coefficient = Integer(match.Groups["sign"].Value + match.Groups["whole"].Value + match.Groups["part"].Value);
        int scale = exp - match.Groups["part"].Length;
        return new Fraction(coefficient * BigInteger.Pow(10, Math.Max(0, scale)), BigInteger.Pow(10, Math.Max(0, -scale)));
    }

    private static BigInteger Integer(string text)
    {
        if (text.TrimStart('+', '-').Length > MaxDigits ||
            !BigInteger.TryParse(text, NumberStyles.AllowLeadingSign, Culture, out var value))
            throw new FormatException("Use an integer with at most 80 digits.");
        return value;
    }

    private static int Exponent(string text, int limit)
    {
        if (!int.TryParse(text, NumberStyles.AllowLeadingSign, Culture, out int exp) || exp < -limit || exp > limit)
            throw new FormatException($"Use an exponent between {-limit} and {limit}.");
        return exp;
    }

    internal static UInt128 RawWord(string text, int width)
    {
        if (text.Length > MaximumLength) throw new FormatException("The hexadecimal input is too long.");
        text = text.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) text = text[2..];
        if (text.Length != width / 4 || !UInt128.TryParse(text, NumberStyles.AllowHexSpecifier, Culture, out var bits))
            throw new FormatException($"Use exactly {width / 4} hexadecimal digits.");
        return bits;
    }

    internal static Fraction[] List(string text)
    {
        if (text.Length > MaximumBatchText) throw new FormatException("The list exceeds the text budget.");
        string[] fields = text.Split(',', StringSplitOptions.TrimEntries);
        if (fields.Length > MaximumListLength)
            throw new FormatException("Enter at most 16 comma-separated values.");
        var values = Array.ConvertAll(fields, field => Parse(field));
        CheckGrowth(values);
        return values;
    }

    internal static void CheckGrowth(IEnumerable<Fraction> values)
    {
        long size = 0;
        foreach (var value in values)
            size += BigInteger.Abs(value.N).GetBitLength() + value.D.GetBitLength();
        if (size > 32768) throw new FormatException("The batch exceeds the exact intermediate bit budget.");
    }
}
