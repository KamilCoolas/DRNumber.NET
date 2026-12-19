using System.Globalization;
using System.Numerics;

namespace DRNumber;

/// <summary>Outcome of an opt-in resource-controlled operation.</summary>
public enum DRNumberOperationStatus
{
    /// <summary>The complete requested operation succeeded.</summary>
    Success,
    /// <summary>The input was invalid.</summary>
    InvalidInput,
    /// <summary>The encoded result exceeds the representable range.</summary>
    OutOfRange,
    /// <summary>The input length or digit count exceeded a limit.</summary>
    InputLimitExceeded,
    /// <summary>A structural or estimated work limit was exceeded.</summary>
    BudgetExceeded,
    /// <summary>Cancellation was observed before committing the result.</summary>
    Cancelled
}

/// <summary>Explicit limits for invariant numerical text. All limits are inclusive; zero is a valid restrictive limit.</summary>
public sealed class DRNumberParseLimits
{
    /// <summary>Creates explicit parsing limits. Negative limits are invalid.</summary>
    public DRNumberParseLimits(int maxInputLength, int maxCoefficientDigits, int maxNumeratorDigits,
        int maxDenominatorDigits, int maxAbsoluteExponent, int maxIntermediateBits, long maxWork)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxInputLength);
        ArgumentOutOfRangeException.ThrowIfNegative(maxCoefficientDigits);
        ArgumentOutOfRangeException.ThrowIfNegative(maxNumeratorDigits);
        ArgumentOutOfRangeException.ThrowIfNegative(maxDenominatorDigits);
        ArgumentOutOfRangeException.ThrowIfNegative(maxAbsoluteExponent);
        ArgumentOutOfRangeException.ThrowIfNegative(maxIntermediateBits);
        ArgumentOutOfRangeException.ThrowIfNegative(maxWork);
        MaxInputLength = maxInputLength;
        MaxCoefficientDigits = maxCoefficientDigits;
        MaxNumeratorDigits = maxNumeratorDigits;
        MaxDenominatorDigits = maxDenominatorDigits;
        MaxAbsoluteExponent = maxAbsoluteExponent;
        MaxIntermediateBits = maxIntermediateBits;
        MaxWork = maxWork;
    }

    /// <summary>Maximum UTF-16 code units or UTF-8 bytes before decoding and trimming.</summary>
    public int MaxInputLength { get; }
    /// <summary>Maximum decimal coefficient digits, including zeros.</summary>
    public int MaxCoefficientDigits { get; }
    /// <summary>Maximum fraction numerator digits, including zeros.</summary>
    public int MaxNumeratorDigits { get; }
    /// <summary>Maximum fraction denominator digits, including zeros.</summary>
    public int MaxDenominatorDigits { get; }
    /// <summary>Maximum absolute decimal exponent.</summary>
    public int MaxAbsoluteExponent { get; }
    /// <summary>Maximum estimated bit length of either materialized input integer, before reduction.</summary>
    public int MaxIntermediateBits { get; }
    /// <summary>Maximum deterministic work estimate: input length plus squared estimated integer bit length.</summary>
    public long MaxWork { get; }
}

internal static class BoundedParsing
{
    internal static DRNumberOperationStatus CheckLength(int length, DRNumberParseLimits limits, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(limits);
        if (token.IsCancellationRequested) return DRNumberOperationStatus.Cancelled;
        if (length > limits.MaxInputLength) return DRNumberOperationStatus.InputLimitExceeded;
        return length > limits.MaxWork ? DRNumberOperationStatus.BudgetExceeded : DRNumberOperationStatus.Success;
    }

    internal static DRNumberOperationStatus Preflight(ReadOnlySpan<char> text, DRNumberParseLimits limits,
        CancellationToken token, int sourceLength, int rawBits)
    {
        var status = CheckLength(sourceLength, limits, token);
        if (status != DRNumberOperationStatus.Success) return status;
        text = text.Trim();
        if (TextCodec.IsRaw(text))
            return Estimate(rawBits, sourceLength, limits);
        int slash = text.IndexOf('/');
        if (slash >= 0)
        {
            status = IntegerDigits(text[..slash], limits.MaxNumeratorDigits, token, out int n);
            if (status != DRNumberOperationStatus.Success) return status;
            status = IntegerDigits(text[(slash + 1)..], limits.MaxDenominatorDigits, token, out int d);
            if (status != DRNumberOperationStatus.Success) return status;
            return Estimate(4L * Math.Max(n, d), sourceLength, limits);
        }

        text = WithoutSign(text);
        int digits = 0, fractional = 0, i = 0;
        bool point = false;
        for (; i < text.Length; i++)
        {
            if ((i & 255) == 0 && token.IsCancellationRequested) return DRNumberOperationStatus.Cancelled;
            char ch = text[i];
            if (ch is >= '0' and <= '9')
            {
                if (++digits > limits.MaxCoefficientDigits) return DRNumberOperationStatus.InputLimitExceeded;
                if (point) fractional++;
            }
            else if (!point && ch == '.') point = true;
            else break;
        }
        if (digits == 0) return DRNumberOperationStatus.InvalidInput;
        long exponent = 0;
        if (i < text.Length)
        {
            if (text[i] is not ('e' or 'E')) return DRNumberOperationStatus.InvalidInput;
            var suffix = text[(i + 1)..];
            bool negative = !suffix.IsEmpty && suffix[0] == '-';
            suffix = WithoutSign(suffix);
            if (suffix.IsEmpty) return DRNumberOperationStatus.InvalidInput;
            for (int j = 0; j < suffix.Length; j++)
            {
                if ((j & 255) == 0 && token.IsCancellationRequested) return DRNumberOperationStatus.Cancelled;
                char ch = suffix[j];
                if (ch is < '0' or > '9') return DRNumberOperationStatus.InvalidInput;
                exponent = exponent * 10 + ch - '0';
                if (exponent > limits.MaxAbsoluteExponent) return DRNumberOperationStatus.BudgetExceeded;
            }
            if (negative) exponent = -exponent;
        }
        long shift = exponent - fractional;
        // Four bits per digit is an upper bound on the size of a decimal coefficient or power.
        // Removing trailing zeros can shift between numerator and denominator but cannot increase this bound.
        long bits = 1 + 4L * Math.Max(digits + Math.Max(0, shift), Math.Max(0, -shift));
        // TextCodec uses a fixed tiny fraction to classify very small values.
        if (shift + digits - 1 < -5000) bits = Math.Max(bits, 4L * 5001 + 1);
        return Estimate(bits, sourceLength, limits);
    }

    private static ReadOnlySpan<char> WithoutSign(ReadOnlySpan<char> text) =>
        !text.IsEmpty && text[0] is '+' or '-' ? text[1..] : text;

    private static DRNumberOperationStatus IntegerDigits(ReadOnlySpan<char> text, int limit,
        CancellationToken token, out int digits)
    {
        text = WithoutSign(text.Trim());
        digits = 0;
        foreach (char ch in text)
        {
            if ((digits & 255) == 0 && token.IsCancellationRequested) return DRNumberOperationStatus.Cancelled;
            if (ch is < '0' or > '9') return DRNumberOperationStatus.InvalidInput;
            if (++digits > limit) return DRNumberOperationStatus.InputLimitExceeded;
        }
        return digits != 0 ? DRNumberOperationStatus.Success : DRNumberOperationStatus.InvalidInput;
    }

    private static DRNumberOperationStatus Estimate(long bits, int length, DRNumberParseLimits limits) =>
        bits > limits.MaxIntermediateBits || bits > 0 && bits > (limits.MaxWork - length) / bits
            ? DRNumberOperationStatus.BudgetExceeded : DRNumberOperationStatus.Success;

    internal static DRNumberOperationStatus Parse<T>(ReadOnlySpan<char> text, DRNumberParseLimits limits,
        Rounding rounding, CancellationToken token, int sourceLength, int rawBits, out T result)
        where T : struct, ISpanParsable<T>
    {
        result = default;
        if (rounding is not (Rounding.BestFraction or Rounding.Binary)) throw new ArgumentOutOfRangeException(nameof(rounding));
        var status = Preflight(text, limits, token, sourceLength, rawBits);
        if (status != DRNumberOperationStatus.Success) return status;
        if (token.IsCancellationRequested) return DRNumberOperationStatus.Cancelled;
        try
        {
            T candidate;
            if (TextCodec.IsRaw(text.Trim()))
            {
                if (!T.TryParse(text, CultureInfo.InvariantCulture, out candidate)) return DRNumberOperationStatus.InvalidInput;
            }
            else
            {
                if (!TextCodec.TryReadFraction(text, CultureInfo.InvariantCulture, out BigInteger n, out BigInteger d))
                    return DRNumberOperationStatus.InvalidInput;
                if (token.IsCancellationRequested) return DRNumberOperationStatus.Cancelled;
                candidate = typeof(T) == typeof(DRNumber64)
                    ? (T)(object)DRNumber64.FromFraction(n, d, rounding)
                    : (T)(object)DRNumber128.FromFraction(n, d, rounding);
            }
            if (token.IsCancellationRequested) return DRNumberOperationStatus.Cancelled;
            result = candidate;
            return DRNumberOperationStatus.Success;
        }
        catch (OverflowException) { return DRNumberOperationStatus.OutOfRange; }
    }

    internal static DRNumberOperationStatus Parse<T>(ReadOnlySpan<byte> text, DRNumberParseLimits limits,
        Rounding rounding, CancellationToken token, int rawBits, out T result) where T : struct, ISpanParsable<T>
    {
        result = default;
        var status = CheckLength(text.Length, limits, token);
        if (status != DRNumberOperationStatus.Success) return status;
        Span<char> decoded = text.Length <= 128 ? stackalloc char[128] : new char[text.Length];
        if (!GenericMathText.TryDecode(text, decoded, out int written)) return DRNumberOperationStatus.InvalidInput;
        return Parse(decoded[..written], limits, rounding, token, text.Length, rawBits, out result);
    }
}

public readonly partial struct DRNumber64
{
    /// <summary>Parses invariant text subject to explicit resource limits and cooperative cancellation.</summary>
    public static DRNumberOperationStatus TryParseBounded(ReadOnlySpan<char> text, DRNumberParseLimits limits,
        Rounding rounding, out DRNumber64 result, CancellationToken cancellationToken = default) =>
        BoundedParsing.Parse(text, limits, rounding, cancellationToken, text.Length, 64, out result);

    /// <summary>Parses strict invariant UTF-8 subject to explicit resource limits and cooperative cancellation.</summary>
    public static DRNumberOperationStatus TryParseBounded(ReadOnlySpan<byte> text, DRNumberParseLimits limits,
        Rounding rounding, out DRNumber64 result, CancellationToken cancellationToken = default) =>
        BoundedParsing.Parse(text, limits, rounding, cancellationToken, 64, out result);
}

public readonly partial struct DRNumber128
{
    /// <summary>Parses invariant text subject to explicit resource limits and cooperative cancellation.</summary>
    public static DRNumberOperationStatus TryParseBounded(ReadOnlySpan<char> text, DRNumberParseLimits limits,
        Rounding rounding, out DRNumber128 result, CancellationToken cancellationToken = default) =>
        BoundedParsing.Parse(text, limits, rounding, cancellationToken, text.Length, 128, out result);

    /// <summary>Parses strict invariant UTF-8 subject to explicit resource limits and cooperative cancellation.</summary>
    public static DRNumberOperationStatus TryParseBounded(ReadOnlySpan<byte> text, DRNumberParseLimits limits,
        Rounding rounding, out DRNumber128 result, CancellationToken cancellationToken = default) =>
        BoundedParsing.Parse(text, limits, rounding, cancellationToken, 128, out result);
}
