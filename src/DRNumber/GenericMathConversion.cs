using System.Numerics;

namespace DRNumber;

internal enum ConversionMode
{
    Checked,
    Saturating,
    Truncating
}

internal static class GenericMathConversion
{
    internal static bool IsInteger<T>() =>
        typeof(T) == typeof(sbyte) || typeof(T) == typeof(byte) ||
        typeof(T) == typeof(short) || typeof(T) == typeof(ushort) || typeof(T) == typeof(char) ||
        typeof(T) == typeof(int) || typeof(T) == typeof(uint) ||
        typeof(T) == typeof(long) || typeof(T) == typeof(ulong) ||
        typeof(T) == typeof(nint) || typeof(T) == typeof(nuint) ||
        typeof(T) == typeof(Int128) || typeof(T) == typeof(UInt128) || typeof(T) == typeof(BigInteger);

    // Check near the range limit using the exact numerator and denominator.
    // Well inside it, avoid constructing a large cross product.
    internal static bool OutsideRange(BigInteger n, BigInteger d, int exponent, int precision)
    {
        n = BigInteger.Abs(n);
        long top = n.GetBitLength() - d.GetBitLength();
        return top >= exponent - 1 &&
            n > (((BigInteger.One << precision) - 1) << (exponent - precision)) * d;
    }

    internal static decimal ToDecimal((BigInteger N, BigInteger D) fraction, ConversionMode mode)
    {
        try { return Conversion.ToDecimal(fraction); }
        catch (OverflowException) when (mode != ConversionMode.Checked)
        {
            return fraction.N.Sign < 0 ? decimal.MinValue : decimal.MaxValue;
        }
    }

    internal static (BigInteger N, BigInteger D) Remainder(
        (BigInteger N, BigInteger D) left, (BigInteger N, BigInteger D) right)
    {
        var (a, b) = left;
        var (c, d) = right;
        return b == d ? (a % c, b) : ((a * d) % (b * c), b * d);
    }
}
