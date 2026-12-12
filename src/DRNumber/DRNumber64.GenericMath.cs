using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;

namespace DRNumber;

public readonly partial struct DRNumber64 : INumber<DRNumber64>, ISignedNumber<DRNumber64>, IMinMaxValue<DRNumber64>
{
    /// <summary>Gets the radix of the exponent, which is two.</summary>
    public static int Radix => 2;
    /// <summary>Gets the number negative one.</summary>
    public static DRNumber64 NegativeOne => -One;
    /// <summary>Gets the largest finite value.</summary>
    public static DRNumber64 MaxValue => new(0x3FF7FFFFFFFFFFFFUL);
    /// <summary>Gets the smallest finite value.</summary>
    public static DRNumber64 MinValue => -MaxValue;

    /// <summary>Adds one using BestFraction.</summary>
    public static DRNumber64 operator ++(DRNumber64 value) => value + One;
    /// <summary>Subtracts one using BestFraction.</summary>
    public static DRNumber64 operator --(DRNumber64 value) => value - One;
    /// <summary>Forms the exact truncating remainder and rounds it using BestFraction.</summary>
    public static DRNumber64 operator %(DRNumber64 left, DRNumber64 right) => Remainder(left, right, Rounding.BestFraction);

    /// <summary>Exact remainder with quotient truncated toward zero, followed by one rounding.</summary>
    public static DRNumber64 Remainder(DRNumber64 left, DRNumber64 right, Rounding rounding)
    {
        var (n, d) = GenericMathConversion.Remainder(left.AsFraction(), right.AsFraction());
        return FromFraction(n, d, rounding);
    }

    int IComparable.CompareTo(object? obj) => obj switch
    {
        null => 1,
        DRNumber64 value => CompareTo(value),
        _ => throw new ArgumentException("Expected a DRNumber64 value.", nameof(obj))
    };

    static int INumber<DRNumber64>.Sign(DRNumber64 value) => value.Signum;
    /// <summary>Returns the magnitude of the first operand with the sign of the second.</summary>
    public static DRNumber64 CopySign(DRNumber64 value, DRNumber64 sign) =>
        FromValidBits((value.Bits & ~Sign) | (sign.Bits & Sign));

    /// <summary>Returns the numerically larger operand.</summary>
    public static DRNumber64 MaxNumber(DRNumber64 x, DRNumber64 y) => Max(x, y);
    /// <summary>Returns the numerically smaller operand.</summary>
    public static DRNumber64 MinNumber(DRNumber64 x, DRNumber64 y) => Min(x, y);

    /// <summary>Returns the operand with the larger absolute value, preferring the positive value on ties.</summary>
    public static DRNumber64 MaxMagnitude(DRNumber64 x, DRNumber64 y)
    {
        int order = Abs(x).CompareTo(Abs(y));
        return order > 0 || (order == 0 && (!x.IsNegative || y.IsNegative)) ? x : y;
    }

    /// <summary>Returns the operand with the smaller absolute value, preferring the negative value on ties.</summary>
    public static DRNumber64 MinMagnitude(DRNumber64 x, DRNumber64 y)
    {
        int order = Abs(x).CompareTo(Abs(y));
        return order < 0 || (order == 0 && (x.IsNegative || !y.IsNegative)) ? x : y;
    }

    /// <summary>Returns the operand with the larger absolute value, preferring the positive value on ties.</summary>
    public static DRNumber64 MaxMagnitudeNumber(DRNumber64 x, DRNumber64 y) => MaxMagnitude(x, y);
    /// <summary>Returns the operand with the smaller absolute value, preferring the negative value on ties.</summary>
    public static DRNumber64 MinMagnitudeNumber(DRNumber64 x, DRNumber64 y) => MinMagnitude(x, y);

    /// <summary>Returns whether the word has the canonical BestFraction encoding for its value.</summary>
    public static bool IsCanonical(DRNumber64 value)
    {
        if (!value.IsRational) return true;
        var (n, d) = value.AsFraction();
        return TryFromFractionExact(n, d, out var canonical) && canonical.Bits == value.Bits;
    }

    /// <summary>Returns false because all instances represent finite real numbers.</summary>
    public static bool IsComplexNumber(DRNumber64 value) => false;
    /// <summary>Returns true because all instances represent finite real numbers.</summary>
    public static bool IsFinite(DRNumber64 value) => true;
    /// <summary>Returns false because all instances represent finite real numbers.</summary>
    public static bool IsImaginaryNumber(DRNumber64 value) => false;
    /// <summary>Returns false because the type has no infinity.</summary>
    public static bool IsInfinity(DRNumber64 value) => false;
    /// <summary>Returns false because the type has no NaN.</summary>
    public static bool IsNaN(DRNumber64 value) => false;
    /// <summary>Returns false because the type has no negative infinity.</summary>
    public static bool IsNegativeInfinity(DRNumber64 value) => false;
    /// <summary>Returns false because the type has no positive infinity.</summary>
    public static bool IsPositiveInfinity(DRNumber64 value) => false;
    /// <summary>Returns true because all instances represent finite real numbers.</summary>
    public static bool IsRealNumber(DRNumber64 value) => true;

    static bool INumberBase<DRNumber64>.IsInteger(DRNumber64 value) => value.IsInteger;
    static bool INumberBase<DRNumber64>.IsNegative(DRNumber64 value) => value.IsNegative;
    static bool INumberBase<DRNumber64>.IsPositive(DRNumber64 value) => !value.IsNegative;
    static bool INumberBase<DRNumber64>.IsZero(DRNumber64 value) => value.IsZero;
    /// <summary>Returns whether the value is finite, nonzero and outside the binary subnormal range.</summary>
    public static bool IsNormal(DRNumber64 value) => !value.IsZero && !IsSubnormal(value);
    /// <summary>Returns whether the stored word represents a nonzero binary subnormal.</summary>
    public static bool IsSubnormal(DRNumber64 value) =>
        !value.IsZero && !value.IsRational && ((value.Bits >> 51) & 2047UL) == 0;

    static bool HasFactorOfTwo(DRNumber64 value)
    {
        value.Parts(out _, out var n, out ulong d, out int e);
        return e + BitOperations.TrailingZeroCount(n) > BitOperations.TrailingZeroCount(d);
    }

    /// <summary>Returns whether the value is a whole number divisible by two.</summary>
    public static bool IsEvenInteger(DRNumber64 value) =>
        value.IsZero || (value.IsInteger && HasFactorOfTwo(value));

    /// <summary>Returns whether the value is a whole number not divisible by two.</summary>
    public static bool IsOddInteger(DRNumber64 value) =>
        !value.IsZero && value.IsInteger && !HasFactorOfTwo(value);

    /// <summary>Converts from a Generic Math source, throwing on overflow or unsupported conversion.</summary>
    public static DRNumber64 CreateChecked<TOther>(TOther value) where TOther : INumberBase<TOther> =>
        TryConvertFrom(value, ConversionMode.Checked, out var result) || TOther.TryConvertToChecked(value, out result)
            ? result : throw new NotSupportedException();

    /// <summary>Converts from a Generic Math source, clamping values outside the finite range.</summary>
    public static DRNumber64 CreateSaturating<TOther>(TOther value) where TOther : INumberBase<TOther> =>
        TryConvertFrom(value, ConversionMode.Saturating, out var result) || TOther.TryConvertToSaturating(value, out result)
            ? result : throw new NotSupportedException();

    /// <summary>Converts from a Generic Math source using the documented truncating conversion policy.</summary>
    public static DRNumber64 CreateTruncating<TOther>(TOther value) where TOther : INumberBase<TOther> =>
        TryConvertFrom(value, ConversionMode.Truncating, out var result) || TOther.TryConvertToTruncating(value, out result)
            ? result : throw new NotSupportedException();

    static bool INumberBase<DRNumber64>.TryConvertFromChecked<TOther>(TOther value, out DRNumber64 result) =>
        TryConvertFrom(value, ConversionMode.Checked, out result);

    static bool INumberBase<DRNumber64>.TryConvertFromSaturating<TOther>(TOther value, out DRNumber64 result) =>
        TryConvertFrom(value, ConversionMode.Saturating, out result);

    static bool INumberBase<DRNumber64>.TryConvertFromTruncating<TOther>(TOther value, out DRNumber64 result) =>
        TryConvertFrom(value, ConversionMode.Truncating, out result);

    static bool INumberBase<DRNumber64>.TryConvertToChecked<TOther>(DRNumber64 value, [MaybeNullWhen(false)] out TOther result) =>
        value.TryConvertTo(ConversionMode.Checked, out result);

    static bool INumberBase<DRNumber64>.TryConvertToSaturating<TOther>(DRNumber64 value, [MaybeNullWhen(false)] out TOther result) =>
        value.TryConvertTo(ConversionMode.Saturating, out result);

    static bool INumberBase<DRNumber64>.TryConvertToTruncating<TOther>(DRNumber64 value, [MaybeNullWhen(false)] out TOther result) =>
        value.TryConvertTo(ConversionMode.Truncating, out result);

    static bool TryConvertFrom<T>(T value, ConversionMode mode, out DRNumber64 result) where T : INumberBase<T>
    {
        if (typeof(T) == typeof(DRNumber64)) result = (DRNumber64)(object)value;
        else if (typeof(T) == typeof(int)) result = FromInt64((int)(object)value);
        else if (typeof(T) == typeof(long)) result = FromInt64((long)(object)value);
        else if (typeof(T) == typeof(ulong)) result = FromUInt64((ulong)(object)value);
        else if (typeof(T) == typeof(decimal)) result = FromDecimal((decimal)(object)value);
        else if (typeof(T) == typeof(double)) result = ConvertDouble((double)(object)value, mode);
        else if (typeof(T) == typeof(float)) result = ConvertDouble((float)(object)value, mode);
        else if (typeof(T) == typeof(Half)) result = ConvertDouble((double)(Half)(object)value, mode);
        else if (typeof(T) == typeof(NFloat)) result = ConvertDouble(((NFloat)(object)value).Value, mode);
        else if (typeof(T) == typeof(DRNumber128)) result = ConvertFraction(((DRNumber128)(object)value).AsFraction(), mode);
        else if (typeof(T) == typeof(BigInteger)) result = ConvertFraction(((BigInteger)(object)value, BigInteger.One), mode);
        else if (typeof(T) == typeof(Int128)) result = (DRNumber64)(Int128)(object)value;
        else if (typeof(T) == typeof(UInt128)) result = (DRNumber64)(UInt128)(object)value;
        else if (typeof(T) == typeof(nuint)) result = FromUInt64((nuint)(object)value);
        else if (GenericMathConversion.IsInteger<T>()) result = FromInt64(long.CreateChecked(value));
        else
        {
            result = default;
            return false;
        }

        return true;
    }

    static DRNumber64 ConvertDouble(double value, ConversionMode mode)
    {
        if (!double.IsFinite(value) || Math.Abs(value) > MaxValue.ToDouble())
        {
            if (mode == ConversionMode.Checked) throw new OverflowException();
            return double.IsNaN(value) ? Zero : value < 0 ? MinValue : MaxValue;
        }

        return FromDouble(value);
    }

    static DRNumber64 ConvertFraction((BigInteger N, BigInteger D) fraction, ConversionMode mode)
    {
        var (n, d) = fraction;
        if (GenericMathConversion.OutsideRange(n, d, 1024, 52))
        {
            if (mode == ConversionMode.Checked) throw new OverflowException();
            return n.Sign < 0 ? MinValue : MaxValue;
        }

        return FromFraction(n, d);
    }

    bool TryConvertTo<T>(ConversionMode mode, [MaybeNullWhen(false)] out T result) where T : INumberBase<T>
    {
        if (typeof(T) == typeof(double)) result = (T)(object)ToDouble();
        else if (typeof(T) == typeof(float)) result = (T)(object)ToSingle();
        else if (typeof(T) == typeof(Half)) result = (T)(object)ToHalf();
        else if (typeof(T) == typeof(NFloat))
        {
            NFloat native = NFloat.Size == sizeof(float) ? new NFloat(ToSingle()) : new NFloat(ToDouble());
            result = (T)(object)native;
        }
        else if (typeof(T) == typeof(decimal)) result = (T)(object)GenericMathConversion.ToDecimal(AsFraction(), mode);
        else if (GenericMathConversion.IsInteger<T>())
        {
            BigInteger whole = ToBigInteger();
            result = mode == ConversionMode.Checked ? T.CreateChecked(whole) : T.CreateSaturating(whole);
        }
        else
        {
            result = default;
            return false;
        }

        return true;
    }
}
