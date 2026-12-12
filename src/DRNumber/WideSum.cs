using System.Numerics;
using System.Runtime.InteropServices;

namespace DRNumber;

/// <summary>
/// Wide state of ExactAccumulator: value = (-1)^negative * N / D * 2^exponent with D odd, held in reusable
/// 64-bit limb buffers. Adding a term allocates nothing once the buffers have grown to the size of the sum.
/// </summary>
internal sealed class WideSum
{
    ulong[] n = new ulong[8], d = new ulong[8], t = new ulong[16], u = new ulong[16], v = new ulong[16];
    int nLen, dLen;
    bool negative;
    int exponent;

    internal bool IsZero => nLen == 0;

    internal void Clear()
    {
        nLen = 0;
        dLen = 0;
        negative = false;
        exponent = 0;
    }

    internal void Load(bool neg, UInt128 magnitude, UInt128 denominator, int exp)
    {
        Clear();
        if (magnitude == 0) return;
        Span<ulong> limbs = stackalloc ulong[2];
        Store(magnitude, limbs);
        Set(ref n, out nLen, limbs);
        Store(denominator, limbs);
        Set(ref d, out dLen, limbs);
        negative = neg;
        exponent = exp;
    }

    /// <summary>Loads n/d exactly (d &gt; 0). Used by the rare BigInteger entry points.</summary>
    internal void Load(BigInteger numerator, BigInteger denominator)
    {
        Clear();
        if (numerator.IsZero) return;
        int tz = (int)BigInteger.TrailingZeroCount(denominator);
        denominator >>= tz;
        negative = numerator.Sign < 0;
        FromBig(BigInteger.Abs(numerator), ref n, out nLen);
        FromBig(denominator, ref d, out dLen);
        exponent = -tz;
    }

    internal (BigInteger N, BigInteger D) ToFraction()
    {
        if (nLen == 0) return (BigInteger.Zero, BigInteger.One);
        BigInteger numerator = ToBig(n, nLen), denominator = ToBig(d, dLen);
        if (negative) numerator = -numerator;
        if (exponent >= 0) numerator <<= exponent; else denominator <<= -exponent;
        return (numerator, denominator);
    }

    /// <summary>Adds (-1)^neg * num / den * 2^e. num is nonzero with no leading zero limbs; den is odd.</summary>
    internal void Add(bool neg, ReadOnlySpan<ulong> num, UInt128 den, int e)
    {
        if (nLen == 0)
        {
            Set(ref n, out nLen, num);
            Span<ulong> limbs = stackalloc ulong[2];
            Store(den, limbs);
            Set(ref d, out dLen, limbs);
            negative = neg;
            exponent = e;
            return;
        }
        int uLen = dLen <= 2 && ((UInt128)(dLen == 2 ? d[1] : 0) << 64 | d[0]) == den
            ? CopyTerm(num) : ScaleByDenominator(num, den);
        if (e > exponent) uLen = ShiftLeft(ref u, uLen, e - exponent);
        else if (e < exponent)
        {
            nLen = ShiftLeft(ref n, nLen, exponent - e);
            exponent = e;
        }
        AddSigned(neg, uLen);
    }

    int CopyTerm(ReadOnlySpan<ulong> term)
    {
        Set(ref u, out int length, term);
        return length;
    }

    int ScaleByDenominator(ReadOnlySpan<ulong> num, UInt128 den)
    {
        UInt128 left = 1;
        int tLen;
        if (den == 1) tLen = Copy(d, dLen, ref t);
        else
        {
            UInt128 remainder = Mod(d, dLen, den);
            UInt128 g = remainder == 0 ? den : FixedWidth.Gcd(den, remainder);
            left = den / g;
            tLen = g == 1 ? Copy(d, dLen, ref t) : DivExact(d, dLen, g, ref t);
        }
        int uLen = Multiply(t, tLen, num, ref u);
        if (left != 1)
        {
            Span<ulong> factor = stackalloc ulong[2];
            Store(left, factor);
            factor = factor[..(factor[1] == 0 ? 1 : 2)];
            nLen = Multiply(n, nLen, factor, ref v);
            (n, v) = (v, n);
            dLen = Multiply(d, dLen, factor, ref v);
            (d, v) = (v, d);
        }
        return uLen;
    }

    void AddSigned(bool neg, int uLen)
    {
        if (negative == neg)
        {
            nLen = AddMagnitude(ref n, nLen, u, uLen);
            return;
        }
        int comparison = Compare(n, nLen, u, uLen);
        if (comparison == 0) { Clear(); return; }
        if (comparison > 0) nLen = Subtract(n, nLen, u, uLen, n);
        else
        {
            Grow(ref n, uLen, true, nLen);
            Array.Clear(n, nLen, uLen - nLen);
            nLen = Subtract(u, uLen, n, nLen, n);
            negative = neg;
        }
    }

    static void Store(UInt128 value, Span<ulong> limbs)
    {
        limbs[0] = (ulong)value;
        limbs[1] = (ulong)(value >> 64);
    }

    static void Grow(ref ulong[] array, int needed, bool keep, int length)
    {
        if (array.Length >= needed) return;
        var bigger = new ulong[Math.Max(needed, array.Length * 2)];
        if (keep) Array.Copy(array, bigger, length);
        array = bigger;
    }

    static int Trim(ulong[] a, int length)
    {
        while (length > 0 && a[length - 1] == 0) length--;
        return length;
    }

    static void Set(ref ulong[] target, out int length, ReadOnlySpan<ulong> value)
    {
        Grow(ref target, value.Length, false, 0);
        value.CopyTo(target);
        length = value.Length;
        while (length > 0 && target[length - 1] == 0) length--;
    }

    static int Copy(ulong[] source, int length, ref ulong[] target)
    {
        Grow(ref target, length, false, 0);
        Array.Copy(source, target, length);
        return length;
    }

    static UInt128 Mod(ulong[] a, int length, UInt128 m)
    {
        UInt128 remainder = 0;
        for (int i = length - 1; i >= 0; i--)
            Wide128.DivRem256(remainder >> 64, (remainder << 64) | a[i], m, out remainder);
        return remainder;
    }

    static int DivExact(ulong[] a, int length, UInt128 m, ref ulong[] target)
    {
        Grow(ref target, length, false, 0);
        UInt128 remainder = 0;
        for (int i = length - 1; i >= 0; i--)
            target[i] = (ulong)Wide128.DivRem256(remainder >> 64, (remainder << 64) | a[i], m, out remainder);
        return Trim(target, length);
    }

    // target = a * b (schoolbook); target must not alias a.
    static int Multiply(ulong[] a, int length, ReadOnlySpan<ulong> b, ref ulong[] target)
    {
        int size = length + b.Length;
        Grow(ref target, size, false, 0);
        var r = target;
        Array.Clear(r, 0, size);
        for (int j = 0; j < b.Length; j++)
        {
            ulong factor = b[j], carry = 0;
            if (factor == 0) continue;
            for (int i = 0; i < length; i++)
            {
                UInt128 product = (UInt128)a[i] * factor + r[i + j] + carry;
                r[i + j] = (ulong)product;
                carry = (ulong)(product >> 64);
            }
            r[length + j] = carry;
        }
        return Trim(r, size);
    }

    static int ShiftLeft(ref ulong[] a, int length, int bits)
    {
        if (length == 0 || bits == 0) return length;
        int limbs = bits >> 6, s = bits & 63;
        Grow(ref a, length + limbs + 1, true, length);
        var r = a;
        for (int i = length; i >= 0; i--)
        {
            ulong high = i < length ? r[i] : 0;
            ulong low = i > 0 ? r[i - 1] : 0;
            r[i + limbs] = s == 0 ? high : (high << s) | (low >> (64 - s));
        }
        Array.Clear(r, 0, limbs);
        return Trim(r, length + limbs + 1);
    }

    static int Compare(ulong[] a, int al, ulong[] b, int bl)
    {
        if (al != bl) return al < bl ? -1 : 1;
        for (int i = al - 1; i >= 0; i--)
            if (a[i] != b[i]) return a[i] < b[i] ? -1 : 1;
        return 0;
    }

    static int AddMagnitude(ref ulong[] a, int al, ulong[] b, int bl)
    {
        int size = Math.Max(al, bl) + 1;
        Grow(ref a, size, true, al);
        var r = a;
        if (al < size) Array.Clear(r, al, size - al);
        ulong carry = 0;
        for (int i = 0; i < size; i++)
        {
            UInt128 sum = (UInt128)r[i] + (i < bl ? b[i] : 0) + carry;
            r[i] = (ulong)sum;
            carry = (ulong)(sum >> 64);
        }
        return Trim(r, size);
    }

    // target = big - small for big >= small; target may alias either operand.
    static int Subtract(ulong[] big, int bl, ulong[] small, int sl, ulong[] target)
    {
        ulong borrow = 0;
        for (int i = 0; i < bl; i++)
        {
            ulong x = big[i], y = i < sl ? small[i] : 0;
            ulong difference = x - y - borrow;
            borrow = (x < y || (x == y && borrow != 0)) ? 1UL : 0UL;
            target[i] = difference;
        }
        return Trim(target, bl);
    }

    static BigInteger ToBig(ulong[] a, int length) =>
        new(MemoryMarshal.AsBytes(a.AsSpan(0, length)), isUnsigned: true, isBigEndian: false);

    static void FromBig(BigInteger value, ref ulong[] target, out int length)
    {
        int bytes = (int)value.GetByteCount(isUnsigned: true);
        int limbs = (bytes + 7) / 8;
        Grow(ref target, limbs, false, 0);
        Array.Clear(target, 0, limbs);
        value.TryWriteBytes(MemoryMarshal.AsBytes(target.AsSpan(0, limbs)), out _, isUnsigned: true, isBigEndian: false);
        length = Trim(target, limbs);
    }
}
