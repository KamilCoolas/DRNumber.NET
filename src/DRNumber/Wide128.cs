using System.Numerics;

namespace DRNumber;

/// <summary>Fixed-width helpers for 128-bit numerators and denominators: division without BigInteger.</summary>
internal static class Wide128
{
    /// <summary>Quotient and remainder of u / v for v &gt; 0. A hardware division on leading digits replaces the
    /// software 128-bit division whenever the quotient is below 2^32.</summary>
    internal static UInt128 DivRem(UInt128 u, UInt128 v, out UInt128 remainder)
    {
        if (u < v) { remainder = u; return 0; }
        if (v <= ulong.MaxValue)
        {
            if (u <= ulong.MaxValue)
            {
                ulong a = (ulong)u, b = (ulong)v;
                remainder = a % b;
                return a / b;
            }
            return Software(u, v, out remainder);
        }
        int shift = FixedWidth.Length(v) - 32;
        UInt128 head = u >> shift;
        if (head > ulong.MaxValue) return Software(u, v, out remainder);
        // The estimate never exceeds the quotient (the divisor is rounded up) and misses it by a few units.
        ulong estimate = (ulong)head / ((ulong)(v >> shift) + 1);
        UInt128 quotient = estimate;
        UInt128 rest = u - quotient * v;
        while (rest >= v) { rest -= v; quotient++; }
        remainder = rest;
        return quotient;
    }

    static UInt128 Software(UInt128 u, UInt128 v, out UInt128 remainder)
    {
        var (quotient, rest) = UInt128.DivRem(u, v);
        remainder = rest;
        return quotient;
    }

    /// <summary>Greatest common divisor by the Euclidean algorithm on 128-bit values.</summary>
    internal static UInt128 Gcd(UInt128 n, UInt128 d)
    {
        while (d > ulong.MaxValue)
        {
            DivRem(n, d, out UInt128 rest);
            n = d;
            d = rest;
        }
        if (d == 0) return n;
        if (n > ulong.MaxValue) n = (ulong)(n % d);
        return FixedWidth.Gcd64((ulong)d, (ulong)n);
    }

    /// <summary>Divides the 256-bit value (high:low) by d. Requires high &lt; d, so the quotient fits 128 bits.</summary>
    internal static UInt128 DivRem256(UInt128 high, UInt128 low, UInt128 d, out UInt128 remainder)
    {
        if (high == 0) return DivRem(low, d, out remainder);
        // Knuth algorithm D with 32-bit limbs.
        Span<uint> dividend = stackalloc uint[9];
        Span<uint> divisor = stackalloc uint[4];
        Span<uint> quotient = stackalloc uint[9];
        for (int i = 0; i < 4; i++)
        {
            dividend[i] = (uint)(low >> (32 * i));
            dividend[i + 4] = (uint)(high >> (32 * i));
            divisor[i] = (uint)(d >> (32 * i));
        }
        int n = 4;
        while (divisor[n - 1] == 0) n--;
        if (n == 1)
        {
            ulong r = (ulong)high, v = divisor[0];
            for (int i = 3; i >= 0; i--)
            {
                ulong current = (r << 32) | dividend[i];
                quotient[i] = (uint)(current / v);
                r = current % v;
            }
            remainder = r;
            return Assemble(quotient);
        }

        int s = BitOperations.LeadingZeroCount(divisor[n - 1]);
        Span<uint> vn = stackalloc uint[4];
        Span<uint> un = stackalloc uint[9];
        for (int i = n - 1; i > 0; i--)
            vn[i] = (divisor[i] << s) | (uint)((ulong)divisor[i - 1] >> (32 - s));
        vn[0] = divisor[0] << s;
        un[8] = (uint)((ulong)dividend[7] >> (32 - s));
        for (int i = 7; i > 0; i--)
            un[i] = (dividend[i] << s) | (uint)((ulong)dividend[i - 1] >> (32 - s));
        un[0] = dividend[0] << s;

        const ulong b = 1UL << 32;
        // high < d makes every quotient limb above index 3 zero.
        for (int j = 3; j >= 0; j--)
        {
            ulong top = ((ulong)un[j + n] << 32) | un[j + n - 1];
            ulong qhat = top / vn[n - 1];
            ulong rhat = top - qhat * vn[n - 1];
            while (qhat >= b || qhat * vn[n - 2] > ((rhat << 32) | un[j + n - 2]))
            {
                qhat--;
                rhat += vn[n - 1];
                if (rhat >= b) break;
            }
            long borrow = 0;
            for (int i = 0; i < n; i++)
            {
                ulong product = qhat * vn[i];
                long t = un[i + j] - borrow - (long)(product & 0xFFFFFFFFUL);
                un[i + j] = (uint)t;
                borrow = (long)(product >> 32) - (t >> 32);
            }
            long last = un[j + n] - borrow;
            un[j + n] = (uint)last;
            quotient[j] = (uint)qhat;
            if (last < 0)
            {
                quotient[j]--;
                ulong carry = 0;
                for (int i = 0; i < n; i++)
                {
                    ulong t = (ulong)un[i + j] + vn[i] + carry;
                    un[i + j] = (uint)t;
                    carry = t >> 32;
                }
                un[j + n] += (uint)carry;
            }
        }
        UInt128 rest = 0;
        for (int i = n - 1; i >= 0; i--)
        {
            uint limb = (un[i] >> s) | (uint)((ulong)un[i + 1] << (32 - s));
            rest = (rest << 32) | limb;
        }
        remainder = rest;
        return Assemble(quotient);
    }

    static UInt128 Assemble(ReadOnlySpan<uint> limbs)
    {
        UInt128 value = 0;
        for (int i = 3; i >= 0; i--) value = (value << 32) | limbs[i];
        return value;
    }
}
