using System.Numerics;

namespace DRNumber;

public readonly partial struct DRNumber64
{
    /// <summary>Gets whether the value equals zero.</summary>
    public bool IsZero => Bits == 0;
    /// <summary>Gets whether the value is less than zero.</summary>
    public bool IsNegative => (Bits & Sign) != 0;
    /// <summary>Gets whether the value is greater than zero.</summary>
    public bool IsPositive => Bits != 0 && (Bits & Sign) == 0;

    /// <summary>-1, 0 or 1.</summary>
    public int Signum => Bits == 0 ? 0 : (Bits & Sign) != 0 ? -1 : 1;

    /// <summary>Returns the nonnegative magnitude.</summary>
    public static DRNumber64 Abs(DRNumber64 value) => new(value.Bits & ~Sign);
    /// <summary>Returns the numerically smaller operand.</summary>
    public static DRNumber64 Min(DRNumber64 left, DRNumber64 right) => left.CompareTo(right) <= 0 ? left : right;
    /// <summary>Returns the numerically larger operand.</summary>
    public static DRNumber64 Max(DRNumber64 left, DRNumber64 right) => left.CompareTo(right) >= 0 ? left : right;

    /// <summary>Restricts a value to the inclusive interval from min to max.</summary>
    public static DRNumber64 Clamp(DRNumber64 value, DRNumber64 min, DRNumber64 max)
    {
        if (min > max) throw new ArgumentException("min must not exceed max.", nameof(min));
        return value < min ? min : value > max ? max : value;
    }

    /// <summary>1 / this, rounded once. Throws DivideByZeroException for zero.</summary>
    public DRNumber64 Reciprocal() => One / this;

    /// <summary>True when the value is a whole number. No allocation.</summary>
    public bool IsInteger
    {
        get
        {
            if (Bits == 0) return true;
            Parts(out _, out ulong n, out ulong d, out int e);
            int tn = BitOperations.TrailingZeroCount(n), td = BitOperations.TrailingZeroCount(d);
            n >>= tn;
            d >>= td;
            if (e + tn - td < 0) return false;
            return d == 1 || FixedWidth.Gcd64(n, d) == d;
        }
    }

    /// <summary>The reduced fraction without allocation, when its numerator fits 127 bits and its denominator 128.</summary>
    public bool TryGetFraction(out Int128 numerator, out UInt128 denominator)
    {
        numerator = 0;
        denominator = 1;
        if (Bits == 0) return true;
        Parts(out bool negative, out ulong n, out ulong d, out int e);
        int tn = BitOperations.TrailingZeroCount(n), td = BitOperations.TrailingZeroCount(d);
        n >>= tn;
        d >>= td;
        e += tn - td;
        if (d != 1)
        {
            ulong g = FixedWidth.Gcd64(n, d);
            if (g != 1) { n /= g; d /= g; }
        }
        UInt128 top = n, bottom = d;
        if (e > 0)
        {
            if (FixedWidth.Length(top) + e > 127) return false;
            top <<= e;
        }
        else if (e < 0)
        {
            if (FixedWidth.Length(bottom) - e > 128) return false;
            bottom <<= -e;
        }
        numerator = negative ? -(Int128)top : (Int128)top;
        denominator = bottom;
        return true;
    }

    // The integer part of a representable value may need more digits than the format holds (a rational near
    // 2^59, for instance), so these results are rounded like any other value.
    /// <summary>Returns the greatest integer at or below the value.</summary>
    public DRNumber64 Floor() => IsInteger ? this : Integral(IntegerRounding.Floor);
    /// <summary>Returns the least integer at or above the value.</summary>
    public DRNumber64 Ceiling() => IsInteger ? this : Integral(IntegerRounding.Ceiling);
    /// <summary>Removes the fractional part by rounding toward zero.</summary>
    public DRNumber64 Truncate() => IsNegative ? Ceiling() : Floor();

    /// <summary>Nearest integer. Midpoints follow <paramref name="mode"/>; the directed modes act as Truncate, Floor
    /// and Ceiling.</summary>
    public DRNumber64 Round(MidpointRounding mode = MidpointRounding.ToEven) => mode switch
    {
        MidpointRounding.ToZero => Truncate(),
        MidpointRounding.ToNegativeInfinity => Floor(),
        MidpointRounding.ToPositiveInfinity => Ceiling(),
        _ => IsInteger ? this : Integral((n, d) => IntegerRounding.Round(n, d, mode))
    };

    DRNumber64 Integral(Func<BigInteger, BigInteger, BigInteger> rule)
    {
        var (n, d) = AsFraction();
        return FromBigInteger(rule(n, d));
    }

    /// <summary>x^exponent computed exactly and rounded once. Throws OverflowException when the exact power exceeds
    /// 4 Mbit before rounding and DivideByZeroException for 0 to a negative power.</summary>
    public static DRNumber64 Pow(DRNumber64 value, int exponent)
    {
        if (exponent == 0) return One;
        if (value.Bits == 0) return exponent > 0 ? default : throw new DivideByZeroException();
        var (n, d) = value.AsFraction();
        var (pn, pd) = IntegerRounding.Power(n, d, exponent);
        return FromFraction(pn, pd);
    }
}
