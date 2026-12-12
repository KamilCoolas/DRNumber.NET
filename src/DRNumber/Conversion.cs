using System.Numerics;

namespace DRNumber;

internal static class Conversion
{
    internal static BigInteger RoundEven(BigInteger numerator, BigInteger denominator)
    {
        BigInteger quotient = BigInteger.DivRem(numerator, denominator, out var remainder);
        int comparison = (2 * remainder).CompareTo(denominator);
        return comparison > 0 || (comparison == 0 && !quotient.IsEven) ? quotient + 1 : quotient;
    }

    internal static (BigInteger N, BigInteger D) FromDouble(double value)
    {
        ulong word = BitConverter.DoubleToUInt64Bits(value);
        int field = (int)((word >> 52) & 2047);
        BigInteger n = (word & ((1UL << 52) - 1)) + (field == 0 ? 0UL : 1UL << 52);
        int exponent = Math.Max(1, field) - 1075;
        if ((word >> 63) != 0) n = -n;
        return (n << Math.Max(exponent, 0), BigInteger.One << Math.Max(-exponent, 0));
    }

    // 10^38 fits in UInt128. The table is initialized on first use.
    private static class DecimalPowers
    {
        internal static readonly UInt128[] Values = Create();

        private static UInt128[] Create()
        {
            var values = new UInt128[39];
            values[0] = 1;
            for (int i = 1; i < values.Length; i++)
                values[i] = values[i - 1] * 10;
            return values;
        }
    }

    internal static UInt128 PowerOfTen(int exponent) => DecimalPowers.Values[exponent];

    internal static void DecimalFraction(decimal value, out UInt128 n, out UInt128 d, out bool negative)
    {
        Span<int> parts = stackalloc int[4];
        decimal.GetBits(value, parts);
        n = (uint)parts[0] | ((UInt128)(uint)parts[1] << 32) | ((UInt128)(uint)parts[2] << 64);
        int flags = parts[3];
        negative = flags < 0;
        d = PowerOfTen((flags >> 16) & 255);
        if (n != 0 && d != 1)
            FixedWidth.Reduce(ref n, ref d);
    }

    internal static (BigInteger N, BigInteger D) FromDecimal(decimal value)
    {
        Span<int> parts = stackalloc int[4];
        decimal.GetBits(value, parts);
        BigInteger n = (uint)parts[0] | ((BigInteger)(uint)parts[1] << 32) | ((BigInteger)(uint)parts[2] << 64);
        return (parts[3] < 0 ? -n : n, BigInteger.Pow(10, (parts[3] >> 16) & 255));
    }

    internal static decimal ToDecimal((BigInteger N, BigInteger D) fraction)
    {
        var (n, d) = fraction;
        bool negative = n.Sign < 0;
        n = BigInteger.Abs(n);
        BigInteger cap = (BigInteger.One << 96) - 1;
        if (n > cap * d) throw new OverflowException("Value exceeds the Decimal range.");
        if (n.IsZero) return decimal.Zero;

        // Compare candidates across scales, including the upper boundary of
        // smaller quanta. Rounding just at the first fitting scale can skip it.
        BigInteger coefficient = BigInteger.Zero, error = n, scaledN = n;
        int scale = 0;
        for (int places = 0; places <= 28; places++)
        {
            BigInteger candidate = BigInteger.Min(cap, RoundEven(scaledN, d));
            BigInteger distance = BigInteger.Abs(scaledN - candidate * d);
            int cmp = distance.CompareTo(error);
            // At a tie, compare parity on the finer of the two decimal grids.
            // A coarser-grid coefficient multiplied by ten is always even.
            if (cmp < 0)
            {
                coefficient = candidate;
                scale = places;
                error = distance;
            }
            if (error.IsZero) break;
            scaledN *= 10;
            error *= 10;
        }
        const ulong mask = uint.MaxValue;
        return new decimal((int)(uint)(coefficient & mask),
            (int)(uint)((coefficient >> 32) & mask), (int)(uint)(coefficient >> 64),
            negative && !coefficient.IsZero, (byte)scale);
    }

    internal static ulong ToBinary((BigInteger N,BigInteger D) fraction, int exponentBits, int fractionBits)
    {
        var (n, d) = fraction;
        ulong sign = n.Sign < 0 ? 1UL << (exponentBits + fractionBits) : 0;
        n = BigInteger.Abs(n);
        if (n.IsZero) return 0;

        int bias = (1 << (exponentBits - 1)) - 1;
        int exponent = (int)(n.GetBitLength() - d.GetBitLength());
        if (exponent >= 0 ? n < d << exponent : n << -exponent < d) exponent--;
        exponent = Math.Max(1 - bias, exponent);
        ulong infinity = ((1UL << exponentBits) - 1) << fractionBits;
        if (exponent > bias) return sign | infinity;
        int quantum = exponent - fractionBits;
        ulong mantissa = (ulong)RoundEven(n << Math.Max(0, -quantum), d << Math.Max(0, quantum));
        ulong hidden = 1UL << fractionBits;
        if (mantissa == 2 * hidden)
        {
            mantissa >>= 1;
            if (++exponent > bias) return sign | infinity;
        }
        return mantissa < hidden ? sign | mantissa :
            sign | ((ulong)(exponent + bias) << fractionBits) | (mantissa - hidden);
    }
}
