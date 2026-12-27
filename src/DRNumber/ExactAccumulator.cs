using System.Numerics;

namespace DRNumber;

/// <summary>
/// Exact running sum of DRNumber values (a Kulisch-style accumulator for rationals).
/// Nothing is rounded while adding; ToDRNumber64/ToDRNumber128 round once at the end.
/// The sum stays in fixed-width integers (UInt128 numerator over a UInt128 odd denominator
/// and a power of two) while it fits, and moves to reusable limb buffers when it does not.
/// </summary>
public sealed class ExactAccumulator
{
    // Fast state: value = (negative ? -1 : 1) * magnitude / denominator * 2^exponent, denominator odd.
    bool negative;
    UInt128 magnitude;
    UInt128 denominator = 1;
    int exponent;
    // Wide state: reusable limb buffers, see WideSum.
    bool wide;
    WideSum? sum;

    /// <summary>Gets whether the exact accumulated value is zero.</summary>
    public bool IsZero => wide ? sum!.IsZero : magnitude == 0;

    /// <summary>True once the sum no longer fits the fixed-width representation.</summary>
    public bool IsWide => wide;

    /// <summary>Resets the accumulated value to zero for reuse.</summary>
    public void Clear()
    {
        negative = false;
        magnitude = 0;
        denominator = 1;
        exponent = 0;
        wide = false;
        sum?.Clear();
    }

    /// <summary>Adds the operand to the accumulator without rounding.</summary>
    public void Add(DRNumber64 x)
    {
        x.Parts(out bool neg, out ulong n, out ulong d, out int e);
        AddTerm(neg, n, d, e);
    }

    /// <summary>Subtracts the operand from the accumulator without rounding.</summary>
    public void Subtract(DRNumber64 x)
    {
        x.Parts(out bool neg, out ulong n, out ulong d, out int e);
        AddTerm(!neg, n, d, e);
    }

    /// <summary>Adds the operand to the accumulator without rounding.</summary>
    public void Add(DRNumber128 x)
    {
        x.Parts(out bool neg, out UInt128 n, out ulong d, out int e);
        AddTerm(neg, n, d, e);
    }

    /// <summary>Subtracts the operand from the accumulator without rounding.</summary>
    public void Subtract(DRNumber128 x)
    {
        x.Parts(out bool neg, out UInt128 n, out ulong d, out int e);
        AddTerm(!neg, n, d, e);
    }

    /// <summary>Adds x*y exactly (a dot-product step).</summary>
    public void AddProduct(DRNumber64 x, DRNumber64 y)
    {
        x.Parts(out bool nx, out ulong an, out ulong ad, out int ae);
        y.Parts(out bool ny, out ulong bn, out ulong bd, out int be);
        if (an == 0 || bn == 0) return;
        // 52+52 bits and 28+28 bits always fit.
        AddTerm(nx != ny, (UInt128)an * bn, (ulong)((UInt128)ad * bd), ae + be);
    }

    /// <summary>Accumulates the exact product of both operands without rounding.</summary>
    public void AddProduct(DRNumber128 x, DRNumber128 y)
    {
        x.Parts(out bool nx, out UInt128 an, out ulong ad, out int ae);
        y.Parts(out bool ny, out UInt128 bn, out ulong bd, out int be);
        if (an == 0 || bn == 0) return;
        // Binary inputs carry a padded significand. Remove padding before
        // estimating product width, otherwise even 1.0 * 1.0 promotes.
        int aShift = (int)UInt128.TrailingZeroCount(an);
        int bShift = (int)UInt128.TrailingZeroCount(bn);
        an >>= aShift;
        bn >>= bShift;
        int scale = ae + be + aShift + bShift;
        UInt128 d = (UInt128)ad * bd;
        if (FixedWidth.Length(an) + FixedWidth.Length(bn) <= 128)
        {
            AddTerm(nx != ny, an * bn, d, scale);
            return;
        }
        // The product needs up to 256 bits.
        var (high, low) = WideSearch.FullProduct(an, bn);
        Span<ulong> limbs = stackalloc ulong[4];
        limbs[0] = (ulong)low; limbs[1] = (ulong)(low >> 64);
        limbs[2] = (ulong)high; limbs[3] = (ulong)(high >> 64);
        int length = 4;
        while (limbs[length - 1] == 0) length--;
        int td = (int)UInt128.TrailingZeroCount(d);
        Promote();
        sum!.Add(nx != ny, limbs[..length], d >> td, scale - td);
    }

    /// <summary>Adds every stored value in the span exactly.</summary>
    public void AddRange(ReadOnlySpan<DRNumber64> values) => AddRangeCore(values);

    /// <summary>Adds every stored value in the span exactly.</summary>
    public void AddRange(ReadOnlySpan<DRNumber128> values) => AddRangeCore(values);

    /// <summary>Adds the exact dot product of two equal-length spans.</summary>
    public void AddProducts(ReadOnlySpan<DRNumber64> x, ReadOnlySpan<DRNumber64> y) => AddProductsCore(x, y);

    /// <summary>Adds the exact dot product of two equal-length spans.</summary>
    public void AddProducts(ReadOnlySpan<DRNumber128> x, ReadOnlySpan<DRNumber128> y) => AddProductsCore(x, y);

    private void AddRangeCore<T>(ReadOnlySpan<T> values) where T : struct
    {
        var prefix = ExactBatch.SumPrefix(values, out int used);
        prefix.AddTo(this);
        ExactBatch.AddTail(this, values[used..]);
    }

    private void AddProductsCore<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y) where T : struct
    {
        var prefix = ExactBatch.DotPrefix(x, y, out int used);
        prefix.AddTo(this);
        ExactBatch.DotTail(this, x[used..], y[used..]);
    }

    /// <summary>Returns the exact state encoded as DRNumber64 when it is representable.</summary>
    public bool TryToDRNumber64Exact(out DRNumber64 result)
    {
        var (n, d) = ToFraction();
        return DRNumber64.TryFromFractionExact(n, d, out result);
    }

    /// <summary>Returns the exact state encoded as DRNumber128 when it is representable.</summary>
    public bool TryToDRNumber128Exact(out DRNumber128 result)
    {
        var (n, d) = ToFraction();
        return DRNumber128.TryFromFractionExact(n, d, out result);
    }

    /// <summary>Adds the exact state of another accumulator without modifying it.</summary>
    /// <remarks>Merging this instance into itself doubles its state. Instances require exclusive access during mutation.</remarks>
    public void Merge(ExactAccumulator other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (other.IsZero) return;
        if (!other.wide)
        {
            AddTerm(other.negative, other.magnitude, other.denominator, other.exponent);
            return;
        }

        var (n, d) = other.sum!.ToFraction();
        AddFraction(n, d);
    }

    /// <summary>Adds the exact fraction n/d.</summary>
    public void AddFraction(BigInteger n, BigInteger d)
    {
        if (d.IsZero) throw new DivideByZeroException();
        if (n.IsZero) return;
        bool neg = n.Sign != d.Sign;
        n = BigInteger.Abs(n);
        d = BigInteger.Abs(d);
        if (n.GetBitLength() <= 128 && d.GetBitLength() <= 128)
        {
            UInt128 numerator = (UInt128)n, denominator = (UInt128)d;
            FixedWidth.Reduce(ref numerator, ref denominator);
            AddTerm(neg, numerator, denominator, 0);
            return;
        }
        AddLargeFraction(neg, n, d);
    }

    void AddLargeFraction(bool neg, BigInteger n, BigInteger d)
    {
        var factor = BigInteger.GreatestCommonDivisor(n, d);
        if (!factor.IsOne) { n /= factor; d /= factor; }
        int tn = (int)BigInteger.TrailingZeroCount(n), td = (int)BigInteger.TrailingZeroCount(d);
        if (n.GetBitLength() - tn <= 128 && d.GetBitLength() - td <= 128)
        {
            AddTerm(neg, (UInt128)(n >> tn), (UInt128)(d >> td), tn - td);
            return;
        }

        Promote();
        if (neg) n = -n;
        if (sum!.IsZero)
        {
            sum.Load(n, d);
            return;
        }
        var (currentN, currentD) = sum!.ToFraction();
        if (currentD == d)
        {
            sum.Load(currentN + n, d);
            return;
        }
        // Use the least common denominator even when the term cannot enter
        // the limb adder. Existing common factors must not accumulate.
        var common = BigInteger.GreatestCommonDivisor(currentD, d);
        var currentScale = d / common;
        sum.Load(currentN * currentScale + n * (currentD / common), currentD * currentScale);
    }

    /// <summary>Returns the exact accumulated value as a reduced signed numerator and positive denominator.</summary>
    public (BigInteger N, BigInteger D) ToFraction()
    {
        var (n, d) = wide ? sum!.ToFraction() : FastValue();
        if (n.IsZero) return (BigInteger.Zero, BigInteger.One);
        var gcd = BigInteger.GreatestCommonDivisor(n, d);
        return gcd.IsOne ? (n, d) : (n / gcd, d / gcd);
    }

    /// <summary>The exact sum rounded once to DRNumber64.</summary>
    public DRNumber64 ToDRNumber64() => ToDRNumber64(Rounding.BestFraction);

    /// <summary>The exact sum rounded once to DRNumber128.</summary>
    public DRNumber128 ToDRNumber128() => ToDRNumber128(Rounding.BestFraction);

    /// <summary>Converts the accumulated value to DRNumber64 using the selected rounding policy.</summary>
    public DRNumber64 ToDRNumber64(Rounding rounding)
    {
        if (IsZero) return default;
        if (!wide && DRNumber64.TryEncodeAccumulated(negative,magnitude,denominator,exponent,rounding,out var value))
            return value;
        var (n,d) = wide ? sum!.ToFraction() : FastValue();
        return DRNumber64.FromFraction(n,d,rounding);
    }

    /// <summary>Converts the accumulated value to DRNumber128 using the selected rounding policy.</summary>
    public DRNumber128 ToDRNumber128(Rounding rounding)
    {
        if (IsZero) return default;
        if (!wide && DRNumber128.TryEncodeAccumulated(negative,magnitude,denominator,exponent,rounding,out var value))
            return value;
        var (n,d) = wide ? sum!.ToFraction() : FastValue();
        return DRNumber128.FromFraction(n,d,rounding);
    }

    (BigInteger N, BigInteger D) FastValue()
    {
        BigInteger n = (BigInteger)magnitude, d = denominator;
        if (negative) n = -n;
        if (exponent >= 0) n <<= exponent; else d <<= -exponent;
        return (n, d);
    }

    void Promote()
    {
        if (wide) return;
        sum ??= new WideSum();
        sum.Load(negative, magnitude, denominator, exponent);
        wide = true;
    }

    // Keep at most 127 bits per summand so same-sign addition cannot overflow.
    static bool TryScale(UInt128 value, UInt128 multiplier, int shift, out UInt128 result)
    {
        result = 0;
        if (FixedWidth.Length(value) + shift > 127) return false;
        if (multiplier != 1 && FixedWidth.Length(value) + FixedWidth.Length(multiplier) + shift > 127)
            return false;
        result = (value * multiplier) << shift;
        return true;
    }

    // Both arguments are odd after normalization. Subtraction preserves
    // the GCD and removing powers of two cannot change an odd divisor.
    static UInt128 ReductionFactor(UInt128 a, UInt128 b)
    {
        while (a > ulong.MaxValue && b > ulong.MaxValue)
        {
            if (a == b) return a;
            if (a > b) (a, b) = (b, a);
            b -= a;
            b >>= (int)UInt128.TrailingZeroCount(b);
        }
        return FixedWidth.Gcd(a, b);
    }

    internal void AddTerm(bool neg, UInt128 n, UInt128 d, int e)
    {
        if (n == 0) return;
        int tn = (int)UInt128.TrailingZeroCount(n);
        n >>= tn;
        int td = (int)UInt128.TrailingZeroCount(d);
        d >>= td;
        e += tn - td;
        if (!wide)
        {
            if (magnitude == 0)
            {
                negative = neg;
                magnitude = n;
                denominator = d;
                exponent = e;
                return;
            }
            UInt128 mulAcc = 1, mulTerm = 1;
            if (denominator != d)
            {
                UInt128 g = FixedWidth.Gcd(denominator,d);
                mulAcc = d/g;
                mulTerm = denominator/g;
            }
            int common = Math.Min(exponent, e);
            if ((mulAcc == 1 || denominator <= UInt128.MaxValue / mulAcc) &&
                TryScale(magnitude, mulAcc, exponent - common, out var left) &&
                TryScale(n, mulTerm, e - common, out var right))
            {
                if (negative == neg) magnitude = left + right;
                else if (left >= right) magnitude = left - right;
                else { magnitude = right - left; negative = neg; }
                exponent = common;
                if (magnitude == 0)
                {
                    negative = false;
                    denominator = 1;
                    exponent = 0;
                    return;
                }
                int tz = (int)UInt128.TrailingZeroCount(magnitude);
                magnitude >>= tz;
                exponent += tz;
                denominator *= mulAcc;
                if (mulAcc != 1 && denominator != 1)
                {
                    var factor = ReductionFactor(magnitude, denominator);
                    if (factor != 1) { magnitude /= factor; denominator /= factor; }
                }
                return;
            }
            Promote();
        }
        Span<ulong> limbs = stackalloc ulong[2];
        limbs[0] = (ulong)n;
        limbs[1] = (ulong)(n >> 64);
        sum!.Add(neg, limbs[..(limbs[1] == 0 ? 1 : 2)], d, e);
    }
}
