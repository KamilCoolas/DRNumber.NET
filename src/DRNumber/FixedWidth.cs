using System.Numerics;

namespace DRNumber;

internal static class FixedWidth
{
    internal static ulong Magnitude(long value) =>
        value < 0 ? unchecked(0UL - (ulong)value) : (ulong)value;

    internal static ulong Gcd64(ulong a, ulong b)
    {
        if (a == b || b == 0) return a;
        if (a == 0) return b;
        if (a == 1 || b == 1) return 1;
        int common = BitOperations.TrailingZeroCount(a | b);
        a >>= BitOperations.TrailingZeroCount(a);
        do
        {
            b >>= BitOperations.TrailingZeroCount(b);
            if (a > b) (a,b)=(b,a);
            b -= a;
        } while (b != 0 && a != 1);
        return a << common;
    }

    // Keep the dyadic scale separate from the odd fields while multiplying.
    internal static void MultiplyFields(ulong a, ulong b, ulong c, ulong d,
        ref int exponent, out UInt128 n, out UInt128 denominator)
    {
        int ta = BitOperations.TrailingZeroCount(a), tb = BitOperations.TrailingZeroCount(b);
        int tc = BitOperations.TrailingZeroCount(c), td = BitOperations.TrailingZeroCount(d);
        a >>= ta;
        b >>= tb;
        c >>= tc;
        d >>= td;
        exponent += ta + tc - tb - td;

        // Cancel equal cross factors before forming the 56- or 116-bit products.
        if (a == d)
            a = d = 1;
        if (c == b)
            c = b = 1;
        n = (UInt128)a * c;
        denominator = (UInt128)b * d;
        // Raw aliases can have an internal common factor.
        if (n != 1 && denominator != 1)
            Reduce(ref n, ref denominator);
    }

    internal static UInt128 Gcd(UInt128 n, UInt128 d)
    {
        if ((n | d) <= ulong.MaxValue) return Gcd64((ulong)n,(ulong)d);
        return Wide128.Gcd(n,d);
    }

    internal static void Reduce(ref UInt128 n, ref UInt128 d)
    {
        if ((n | d) <= ulong.MaxValue)
        {
            ulong a=(ulong)n, b=(ulong)d, factor=Gcd64(a,b);
            if (factor!=1) { n=a/factor; d=b/factor; }
            return;
        }
        var gcd=Gcd(n,d);
        if (gcd!=1) { n/=gcd; d/=gcd; }
    }

    internal static void Cancel(ref ulong n, ref ulong d)
    {
        if (n==d) { n=1; d=1; return; }
        ulong gcd=Gcd64(n,d);
        if (gcd!=1) { n/=gcd; d/=gcd; }
    }

    internal static (BigInteger N, BigInteger D) MultiplyReduced(
        BigInteger a, BigInteger b, BigInteger c, BigInteger d)
    {
        if (d.IsZero) throw new DivideByZeroException();
        if (a.IsZero || c.IsZero) return (0,1);
        // AsFraction supplies internally reduced pairs. After cancellation the
        // resulting product is reduced. A division may pass a negative d.
        var left=BigInteger.GreatestCommonDivisor(a,d);
        var right=BigInteger.GreatestCommonDivisor(c,b);
        return ((a/left)*(c/right),(b/right)*(d/left));
    }

    // Same convergents and same candidate order as the BigInteger walk.
    internal static (ulong P, ulong Q, ulong OtherP, ulong OtherQ)
        BoundedNeighbors(BigInteger n, BigInteger d, ulong limit)
    {
        ulong a=0,b=1,c=1,f=0;
        while (!d.IsZero && (n.GetBitLength() > 128 || d.GetBitLength() > 128))
        {
            var k=BigInteger.DivRem(n,d,out var remainder);
            ulong steps=Allowed(a,b,c,f,limit);
            if (k>steps) return (a+steps*c,b+steps*f,c,f);
            (a,c)=(c,a+(ulong)k*c);
            (b,f)=(f,b+(ulong)k*f);
            (n,d)=(d,remainder);
        }
        if (d.IsZero) return (c,f,0,0);
        return BoundedNeighbors((UInt128)n,(UInt128)d,limit,a,b,c,f);
    }

    internal static (ulong P, ulong Q, ulong OtherP, ulong OtherQ)
        BoundedNeighbors(UInt128 u, UInt128 v, ulong limit,
                         ulong a=0, ulong b=1, ulong c=1, ulong f=0)
    {
        while (v!=0 && (u | v)>ulong.MaxValue)
        {
            ResearchTrace.Mark("continued-fraction-step");
            if (u >= v)
            {
                UInt128 difference = u - v;
                if (difference < v && c <= limit - a && f <= limit - b)
                {
                    (a, c) = (c, a + c);
                    (b, f) = (f, b + f);
                    (u, v) = (v, difference);
                    continue;
                }
            }
            ResearchTrace.Mark("continued-fraction-wide-division");
            ulong steps=Allowed(a,b,c,f,limit);
            var quotient=Wide128.DivRem(u,v,out var remainder);
            if (quotient>steps) return (a+steps*c,b+steps*f,c,f);
            (a,c)=(c,a+(ulong)quotient*c);
            (b,f)=(f,b+(ulong)quotient*f);
            (u,v)=(v,remainder);
        }
        ulong x=(ulong)u,y=(ulong)v;
        while (y!=0)
        {
            ulong steps=Allowed(a,b,c,f,limit), quotient=x/y;
            if (quotient>steps) return (a+steps*c,b+steps*f,c,f);
            (a,c)=(c,a+quotient*c);
            (b,f)=(f,b+quotient*f);
            (x,y)=(y,x%y);
        }
        return (c,f,0,0);
    }

    static ulong Allowed(ulong a, ulong b, ulong c, ulong d, ulong limit) =>
        Math.Min(c==0 ? limit : (limit-a)/c, d==0 ? limit : (limit-b)/d);

    internal static int Length(UInt128 value) => 128-(int)UInt128.LeadingZeroCount(value);

    // Sign of a*2^ea - b*2^eb for a, b > 0, without leaving 128 bits.
    internal static int CompareScaled(UInt128 a, int ea, UInt128 b, int eb)
    {
        int k = ea - eb;
        if (k >= 0)
        {
            if (Length(a) + k > 128) return 1;   // a*2^k >= 2^128 > b
            a <<= k;
        }
        else
        {
            if (Length(b) - k > 128) return -1;
            b <<= -k;
        }
        return a < b ? -1 : a > b ? 1 : 0;
    }

    internal static void ReducePowerOfTwo(ref UInt128 n, ref int exponent)
    {
        int shift=(int)UInt128.TrailingZeroCount(n);
        n >>= shift;
        exponent += shift;
    }

    // For narrow aligned sums, leave the significands in machine registers.
    internal static bool TryAdd64(ulong x, int ex, ulong y, int ey, bool subtract,
        out ulong word, out bool flipped)
    {
        word=0;
        flipped=false;
        int common=Math.Min(ex,ey), shiftX=ex-common, shiftY=ey-common;
        int reserve=subtract ? 0 : 1;
        if (shiftX+reserve>BitOperations.LeadingZeroCount(x) ||
            shiftY+reserve>BitOperations.LeadingZeroCount(y))
            return false;
        x <<= shiftX;
        y <<= shiftY;
        flipped=subtract && y>x;
        ulong n=subtract ? (flipped ? y-x : x-y) : x+y;
        if (n==0) return true;
        int length=64-BitOperations.LeadingZeroCount(n);
        int top=common+length-1;
        if (top < -1022 || top > 1023) return false;
        int drop=length-52;
        if (drop>0)
        {
            ulong mask=(1UL<<drop)-1;
            ulong remainder=n&mask;
            n >>= drop;
            if (remainder!=0)
            {
                if (!OutsideRationalEnvelope(top,60)) return false;
                ulong midpoint=1UL<<(drop-1);
                if (remainder>midpoint || (remainder==midpoint && (n&1)!=0)) n++;
                if (n==1UL<<52) { n >>= 1; top++; }
                if (top>1023) return false;
            }
        }
        else n <<= -drop;
        word=((ulong)(top+1023)<<51)|(n-(1UL<<51));
        return true;
    }

    // All nonzero rational values lie strictly between 2^-bound and 2^bound.
    // These margins put the entire interval between the two adjacent binary
    // values outside that envelope, even at a binade boundary.
    internal static bool OutsideRationalEnvelope(int top, int bound) =>
        top>=bound+1 || top<=-bound-2;

    internal static bool TryBinary(UInt128 x, int ex, UInt128 y, int ey, bool subtract,
        bool multiply, int bias, int fraction, int rationalBound, out UInt128 word, out bool flipped)
    {
        word=0;
        flipped=false;
        if (x==0 || y==0)
            return multiply || TryPack(x==0 ? y : x,x==0 ? ey : ex,bias,fraction,rationalBound,out word);
        ReducePowerOfTwo(ref x,ref ex);
        ReducePowerOfTwo(ref y,ref ey);
        if (multiply)
        {
            if (Length(x)+Length(y)>128) return false;
            return TryPack(x*y,ex+ey,bias,fraction,rationalBound,out word);
        }

        int common=Math.Min(ex,ey), shiftX=ex-common, shiftY=ey-common;
        int capacity=subtract ? 128 : 127;
        if (Length(x)+shiftX>capacity || Length(y)+shiftY>capacity) return false;
        x <<= shiftX;
        y <<= shiftY;
        if (!subtract) return TryPack(x+y,common,bias,fraction,rationalBound,out word);
        flipped=y>x;
        return TryPack(flipped ? y-x : x-y,common,bias,fraction,rationalBound,out word);
    }

    static bool TryPack(UInt128 n, int exponent, int bias, int fraction, int rationalBound,
        out UInt128 word)
    {
        word=0;
        if (n==0) return true;
        int length=Length(n), top=exponent+length-1;
        if (top>bias) return false;
        int quantum=Math.Max(top,1-bias)-fraction;
        int drop=quantum-exponent;
        if (drop>0)
        {
            bool mayRound=OutsideRationalEnvelope(top,rationalBound);
            if (drop>128) return mayRound;
            UInt128 half=UInt128.One<<(drop-1);
            UInt128 remainder=n & (half|(half-1));
            if (remainder!=0 && !mayRound) return false;
            n=drop==128 ? 0 : n>>drop;
            if (remainder>half || (remainder==half && (n&1)!=0)) n++;
        }
        else n <<= -drop;
        UInt128 hidden=UInt128.One<<fraction;
        if (n==2*hidden)
        {
            top++;
            n >>= 1;
            if (top>bias) return false;
        }
        word=n<hidden ? n : ((UInt128)(Math.Max(top,1-bias)+bias)<<fraction)|(n-hidden);
        return true;
    }
}
