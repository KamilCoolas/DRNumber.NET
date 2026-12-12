using System.Numerics;

readonly record struct Layout(int Fraction, int Bias, int Field, int ExpBits)
{
    public int MinRational => -(1 << (ExpBits - 1));
    public int MaxRational => -MinRational - 1;
    public UInt128 Mode => UInt128.One << (Fraction + (BitOperations.Log2((uint)Bias + 1) + 2));
    public UInt128 Sign => Mode >> 1;
    public UInt128 MaxBinary => ((UInt128)(2 * Bias + 1) << Fraction) - 1;
}

// Independent reference: binary search over binary words and a Stern–Brocot
// search with both field limits. No continued-fraction or codec helpers.
static class Oracle
{
    public static (BigInteger N, BigInteger D) BinaryValue(UInt128 word, Layout f)
    {
        var hidden = UInt128.One << f.Fraction;
        int exponent = (int)(word >> f.Fraction);
        var n = (BigInteger)((word & (hidden - 1)) + (exponent == 0 ? 0 : hidden));
        return Scale(n, 1, Math.Max(exponent, 1) - f.Bias - f.Fraction);
    }

    public static (BigInteger N, BigInteger D) Scale(BigInteger n, BigInteger d, int exponent) =>
        (n << Math.Max(exponent,0), d << Math.Max(-exponent,0));

    public static UInt128 NearestBinary(BigInteger signed, BigInteger d, Layout f)
    {
        BigInteger n = BigInteger.Abs(signed);
        UInt128 low = 0, high = f.MaxBinary;
        while (low < high)
        {
            UInt128 middle = low + ((high - low + 1) >> 1);
            var v = BinaryValue(middle, f);
            if (v.N * d <= n * v.D) low = middle;
            else high = middle - 1;
        }
        UInt128 best = low;
        var value = BinaryValue(best, f);
        BigInteger bestN = BigInteger.Abs(value.N * d - n * value.D), bestD = value.D;
        if (bestN != 0 && best < f.MaxBinary)
        {
            var next = BinaryValue(best+1, f);
            BigInteger error = BigInteger.Abs(next.N*d - n*next.D);
            var compare = (error * bestD).CompareTo(bestN * next.D);
            if (compare < 0 || (compare == 0 && (best & 1) != 0)) best++;
        }
        return WithSign(best, signed, f);
    }

    public static UInt128 Nearest(BigInteger signed, BigInteger d, Layout f, bool fullSweep = false)
    {
        BigInteger n = BigInteger.Abs(signed);
        UInt128 low = 0, high = f.MaxBinary;
        while (low < high)
        {
            UInt128 middle = low + ((high - low + 1) >> 1);
            var v = BinaryValue(middle, f);
            if (v.N * d <= n * v.D) low = middle;
            else high = middle - 1;
        }
        UInt128 best = low;
        var value = BinaryValue(best, f);
        BigInteger bestN = BigInteger.Abs(value.N * d - n * value.D), bestD = value.D;
        if (bestN != 0 && best < f.MaxBinary)
        {
            var next = BinaryValue(best+1, f);
            BigInteger error = BigInteger.Abs(next.N*d - n*next.D);
            var compare = (error * bestD).CompareTo(bestN * next.D);
            if (compare < 0 || (compare == 0 && (best & 1) != 0))
            {
                best++;
                bestN=error;
                bestD=next.D;
            }
        }
        if (!fullSweep && bestN == 0) return WithSign(best, signed, f);
        BigInteger limit = (BigInteger.One << f.Field)-1;
        for (int e=f.MinRational; e<=f.MaxRational; e++)
        {
            var minimum = Scale(1, limit, e);
            var maximum = Scale(limit, 1, e);
            if (!fullSweep && ((minimum.N*d - n*minimum.D)*bestD >= bestN*minimum.D ||
                (n*maximum.D - maximum.N*d)*bestD >= bestN*maximum.D))
                continue;
            var target = Scale(n,d,-e);
            var pair = Neighbors(target.N,target.D,limit);
            Consider(pair.LN,pair.LD);
            Consider(pair.HN,pair.HD);
            if (!fullSweep && bestN.IsZero) break;

            void Consider(BigInteger p, BigInteger q)
            {
                if (p.IsZero || q.IsZero) return;
                var candidate = Scale(p,q,e);
                BigInteger error = BigInteger.Abs(candidate.N*d-n*candidate.D);
                if (error*bestD >= bestN*candidate.D) return;
                bestN=error;
                bestD=candidate.D;
                best=f.Mode | ((UInt128)(e & ((1 << f.ExpBits)-1)) << (2*f.Field))
                    | ((UInt128)p << f.Field) | (UInt128)q;
            }
        }
        return WithSign(best, signed, f);
    }

    static UInt128 WithSign(UInt128 word, BigInteger signed, Layout f) =>
        word != 0 && signed.Sign < 0 ? word | f.Sign : word;

    public static (BigInteger LN, BigInteger LD, BigInteger HN, BigInteger HD)
        Neighbors(BigInteger n, BigInteger d, BigInteger limit)
    {
        BigInteger a=0,b=1,c=1,e=0;
        while (a+c <= limit && b+e <= limit)
        {
            var left = n*b-d*a;
            var right = d*c-n*e;
            if (left.IsZero) return (a,b,a,b);
            if (right.IsZero) return (c,e,c,e);
            if (left >= right)
            {
                var jump = BigInteger.Min(left/right, Bound(a,b,c,e,limit));
                (a,b)=(a+jump*c,b+jump*e);
            }
            else
            {
                var jump = BigInteger.Min(right/left, Bound(c,e,a,b,limit));
                (c,e)=(c+jump*a,e+jump*b);
            }
        }
        if (n*b == d*a) return (a,b,a,b);
        if (n*e == d*c) return (c,e,c,e);
        return (a,b,c,e);
    }

    static BigInteger Bound(BigInteger a, BigInteger b, BigInteger c, BigInteger d, BigInteger limit) =>
        BigInteger.Min(c.IsZero ? limit : (limit-a)/c, d.IsZero ? limit : (limit-b)/d);
}
