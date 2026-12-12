using System.Numerics;

namespace DRNumber;

/// <summary>Integer rounding of exact fractions, shared by DRNumber64 and DRNumber128.</summary>
internal static class IntegerRounding
{
    internal static BigInteger Floor(BigInteger n, BigInteger d)
    {
        var q = BigInteger.DivRem(n, d, out var r);
        return r.Sign < 0 ? q - 1 : q;
    }

    internal static BigInteger Ceiling(BigInteger n, BigInteger d) => -Floor(-n, d);

    internal static BigInteger Round(BigInteger n, BigInteger d, MidpointRounding mode)
    {
        var floor = Floor(n, d);
        var twice = 2 * (n - floor * d);
        int comparison = twice.CompareTo(d);
        if (comparison < 0) return floor;
        if (comparison > 0) return floor + 1;
        return mode switch
        {
            MidpointRounding.ToEven => floor.IsEven ? floor : floor + 1,
            MidpointRounding.AwayFromZero => n.Sign > 0 ? floor + 1 : floor,
            _ => throw new ArgumentException("Only ToEven and AwayFromZero select between two integers.", nameof(mode))
        };
    }

    /// <summary>Largest total operand size, in bits, that Pow computes exactly before one final rounding.</summary>
    internal const long MaxPowerBits = 1L << 22;

    internal static (BigInteger N, BigInteger D) Power(BigInteger n, BigInteger d, int exponent)
    {
        long k = Math.Abs((long)exponent);
        long size = Math.Max((long)n.GetBitLength(), (long)d.GetBitLength()) * k;
        if (size > MaxPowerBits) throw new OverflowException("The exact power is too large.");
        if (exponent < 0) (n, d) = (d, n);
        if (d.Sign < 0) { n = -n; d = -d; }
        return (BigInteger.Pow(n, (int)k), BigInteger.Pow(d, (int)k));
    }
}
