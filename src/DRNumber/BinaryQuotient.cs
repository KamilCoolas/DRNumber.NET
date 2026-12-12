using System.Numerics;

namespace DRNumber;

internal static class BinaryQuotient
{
    // Bit-length alignment shifts only the shorter operand, and never beyond
    // the length of the longer operand.
    internal static int FloorLog(UInt128 numerator, UInt128 denominator)
    {
        int log = FixedWidth.Length(numerator) - FixedWidth.Length(denominator);
        bool below = log >= 0 ? numerator < (denominator << log) : (numerator << -log) < denominator;
        return below ? log - 1 : log;
    }

    internal static void Normalize(ref UInt128 numerator, ref UInt128 denominator, ref int scale)
    {
        FixedWidth.ReducePowerOfTwo(ref numerator, ref scale);
        int denominatorScale = 0;
        FixedWidth.ReducePowerOfTwo(ref denominator, ref denominatorScale);
        scale -= denominatorScale;
    }

    internal static ulong Round64(ulong numerator, ulong denominator, int scale, int top, out UInt128 distance)
    {
        const ulong hidden = 1UL << 51;
        distance = 0;
        if (top > 1023)
            throw new OverflowException();
        if (top < -1074)
            return 0;

        int exponent = Math.Max(top, -1022);
        int shift = scale - exponent + 51;
        UInt128 dividend = numerator;
        if (shift < 0)
            denominator <<= -shift;
        else
            dividend <<= shift;

        var (quotient, remainder) = UInt128.DivRem(dividend, denominator);
        ulong significand = (ulong)quotient;
        ulong error = (ulong)remainder;
        ulong complement = denominator - error;
        if (error > complement || (error == complement && (significand & 1) != 0))
        {
            significand++;
            error = complement;
        }

        if (significand == 2 * hidden)
        {
            significand >>= 1;
            if (++exponent > 1023)
                throw new OverflowException();
        }

        distance = error;
        return significand < hidden ? significand
            : ((ulong)(exponent + 1023) << 51) | (significand - hidden);
    }

    // The caller has already checked for zero operands. Keep the quotient's
    // power of two separate, including when rounding on the subnormal grid.
    internal static UInt128 Round(UInt128 numerator, UInt128 denominator, int scale, int top,
        int bias, int fractionBits, out UInt128 error)
    {
        error = 0;
        if (top > bias)
            throw new OverflowException();

        int minNormal = 1 - bias;
        int exponent = Math.Max(top, minNormal);
        int shift = scale - exponent + fractionBits;
        if (top < minNormal - fractionBits - 1)
            return 0;

        UInt128 significand;
        if (shift < 0)
        {
            // At or above half the least subnormal, this shifted divisor
            // has at most one more bit than the original numerator.
            denominator <<= -shift;
            (significand, error) = UInt128.DivRem(numerator, denominator);
        }
        else if (FixedWidth.Length(numerator) + shift <= 128)
        {
            (significand, error) = UInt128.DivRem(numerator << shift, denominator);
        }
        else
        {
            // The quotient has at most fractionBits+1 bits. The dividend has
            // at most bitlength(denominator)+fractionBits+1 (224 bits in DR128).
            UInt128 high = shift < 128 ? numerator >> (128 - shift) : numerator << (shift - 128);
            UInt128 low = shift < 128 ? numerator << shift : 0;
            significand = Wide128.DivRem256(high, low, denominator, out error);
        }

        UInt128 complement = denominator - error;
        if (error > complement || (error == complement && (significand & 1) != 0))
        {
            significand++;
            error = complement;
        }

        UInt128 hidden = UInt128.One << fractionBits;
        if (significand == 2 * hidden)
        {
            significand >>= 1;
            if (++exponent > bias)
                throw new OverflowException();
        }
        return significand < hidden ? significand
            : ((UInt128)(exponent + bias) << fractionBits) | (significand - hidden);
    }
}
