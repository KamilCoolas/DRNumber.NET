using System.Numerics;

namespace DRNumber;

internal static class ScaledRemainder
{
    internal static bool TryCompute(UInt128 a, ulong b, int k, UInt128 c, ulong d, int l,
        out UInt128 numerator, out UInt128 denominator, out int scale)
    {
        numerator = 0;
        denominator = 1;
        scale = 0;
        if (c == 0) throw new DivideByZeroException();
        if (a == 0) return true;

        FixedWidth.ReducePowerOfTwo(ref a, ref k);
        FixedWidth.ReducePowerOfTwo(ref c, ref l);
        int tb = BitOperations.TrailingZeroCount(b), td = BitOperations.TrailingZeroCount(d);
        b >>= tb;
        d >>= td;
        k -= tb;
        l -= td;

        if (b == d)
            denominator = b;
        else
        {
            if (FixedWidth.Length(a) + FixedWidth.Length(d) > 128 ||
                FixedWidth.Length(c) + FixedWidth.Length(b) > 128)
                return false;
            a *= d;
            c *= b;
            denominator = (UInt128)b * d;
        }

        int shift = k - l;
        scale = Math.Min(k, l);
        if (shift < 0)
        {
            // When the aligned divisor exceeds 128 bits, its value is
            // strictly larger than the admitted 128-bit dividend.
            numerator = FixedWidth.Length(c) - shift > 128 ? a : a % (c << -shift);
        }
        else if (FixedWidth.Length(a) + shift <= 128)
            numerator = (a << shift) % c;
        else
            numerator = ShiftModulo(a % c, shift, c);
        return true;
    }

    private static UInt128 ShiftModulo(UInt128 residue, int shift, UInt128 modulus)
    {
        if (residue == 0) return 0;
        if (shift <= 128)
        {
            UInt128 high = residue >> (128 - shift);
            UInt128 low = shift == 128 ? 0 : residue << shift;
            Wide128.DivRem256(high, low, modulus, out UInt128 result);
            return result;
        }

        UInt128 power = 2 % modulus;
        while (shift > 0)
        {
            if ((shift & 1) != 0) residue = MultiplyModulo(residue, power, modulus);
            shift >>= 1;
            if (shift != 0) power = MultiplyModulo(power, power, modulus);
        }
        return residue;
    }

    private static UInt128 MultiplyModulo(UInt128 a, UInt128 b, UInt128 modulus)
    {
        // Both factors are below modulus, hence high < modulus and the
        // existing division kernel's quotient fits in UInt128.
        if (modulus <= ulong.MaxValue) return a * b % modulus;
        var (high, low) = WideSearch.FullProduct(a, b);
        Wide128.DivRem256(high, low, modulus, out UInt128 remainder);
        return remainder;
    }
}
