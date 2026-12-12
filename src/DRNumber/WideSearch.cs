using System.Numerics;

namespace DRNumber;

internal static class WideSearch
{
    internal static bool TryFind(BigInteger n, BigInteger d, int first, int last,
        BigInteger bestError, BigInteger bestDenominator, ulong limit,
        out (ulong N, ulong D, int Exponent) winner)
    {
        winner=default;
        int field=64-BitOperations.LeadingZeroCount(limit);

        // Shifted operands and the candidate denominator must fit in one word.
        // The products that form the error may use two words.
        if (n.GetBitLength()+Math.Max(0,-first)>128 ||
            d.GetBitLength()+Math.Max(0,last)>128 ||
            field+Math.Max(0,-first)>128 ||
            bestError.GetBitLength()>128 || bestDenominator.GetBitLength()>128)
            return false;

        UInt128 numerator=(UInt128)n, denominator=(UInt128)d;
        (UInt128 High, UInt128 Low) error=(0,(UInt128)bestError);
        UInt128 errorDenominator=(UInt128)bestDenominator;
        bool narrow=n.GetBitLength()+Math.Max(0,-first)+field<=128 &&
                    d.GetBitLength()+Math.Max(0,last)+field<=128;
        (ulong N, ulong D, int Exponent) selected=default;
        for(int exponent=first;exponent<=last;exponent++)
        {
            int down=Math.Max(0,-exponent);
            UInt128 targetN=numerator<<down, targetD=denominator<<Math.Max(0,exponent);
            var (p,q,otherP,otherQ)=FixedWidth.BoundedNeighbors(targetN,targetD,limit);
            Consider(p,q);
            Consider(otherP,otherQ);

            void Consider(ulong a, ulong b)
            {
                if (a==0 || b==0) return;
                (UInt128 High, UInt128 Low) diff;
                if (narrow)
                {
                    UInt128 left=targetN*b, right=targetD*a;
                    diff=(0,left>=right?left-right:right-left);
                }
                else diff=Distance(targetN,b,targetD,a);
                UInt128 den=(UInt128)b<<down;
                int comparison=diff.High==0 && error.High==0 ?
                    CompareProducts(diff.Low,errorDenominator,error.Low,den) :
                    CompareScaled(diff,errorDenominator,error,den);
                if (comparison>0 || (comparison==0 &&
                    (selected.N==0 || selected.Exponent!=exponent ||
                     (UInt128)a*selected.D >= (UInt128)selected.N*b)))
                    return;
                selected=(a,b,exponent);
                error=diff;
                errorDenominator=den;
            }
        }
        winner=selected;
        return true;
    }

    // Keep this entry point for the independent small-layout kernel replay.
    internal static TwoExponentResult TryBestTwoExponents(UInt128 n, UInt128 d, int i0, UInt128 binaryError,
        UInt128 binaryDenominator, ulong limit, int fieldBits, int minExponent, int maxExponent) =>
        BestTwoExponents(n,d,i0,i0+1,binaryError,binaryDenominator,(int)UInt128.TrailingZeroCount(binaryDenominator),limit,fieldBits,minExponent,maxExponent);

    internal static TwoExponentResult TryBestTwoExponentsShifted(UInt128 n, UInt128 d, int i0, UInt128 binaryError,
        int binaryShift, ulong limit, int fieldBits, int minExponent, int maxExponent) =>
        BestTwoExponents(n,d,i0,i0+1,binaryError,binaryShift<128 ? UInt128.One<<binaryShift : 0,
            binaryShift,limit,fieldBits,minExponent,maxExponent);

    internal static TwoExponentResult TryBestScaledQuotient(UInt128 n, UInt128 d, int scale, int top,
        UInt128 binaryError, int fractionBits, ulong limit, int fieldBits, int minExponent, int maxExponent)
    {
        int first = top, last = top + 1;
        // A rational that can beat the nearest binary lies between the
        // adjacent binary values. Below the lower edge, those values are
        // at most 2^minExponent. At that edge any such rational can move its
        // numerator up without exceeding its denominator. At the upper
        // edge the dual holds for the denominator.
        if (top < minExponent)
            first = last = minExponent;
        else if (top >= maxExponent)
            first = last = maxExponent;

        int binaryShift = fractionBits - (top - scale);
        first -= scale;
        last -= scale;
        if (binaryShift < Math.Max(0, -first))
            return default;

        // A clamped window has a single exponent. At most one target
        // field needs a wide shift, so one wide Euclidean step suffices.
        if (first == last && FixedWidth.Length(first < 0 ? n : d) + Math.Abs(first) > 128)
            return BestWideBoundary(n, d, first, scale, binaryError, binaryShift,
                limit, fieldBits, minExponent);

        var best = BestTwoExponents(n, d, first, last, binaryError,
            binaryShift < 128 ? UInt128.One << binaryShift : 0, binaryShift,
            limit, fieldBits, minExponent - scale, maxExponent - scale);
        return best.N == 0 ? best : best with { Exponent = best.Exponent + scale };
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static TwoExponentResult BestWideBoundary(UInt128 n, UInt128 d, int relativeExponent, int scale,
        UInt128 binaryError, int binaryShift, ulong limit, int fieldBits,
        int minExponent)
    {
        bool wideNumerator = relativeExponent < 0;
        int shift = Math.Abs(relativeExponent);
        UInt128 wide = wideNumerator ? n : d;
        UInt128 divisor = wideNumerator ? d : n;
        // Reserve room for a candidate field in the error products. The
        // historical DR128 boundary targets use at most 170 bits.
        if (FixedWidth.Length(wide) + shift + fieldBits > 256)
            return default;

        UInt128 high = shift < 128 ? wide >> (128 - shift) : wide << (shift - 128);
        UInt128 low = shift < 128 ? wide << shift : 0;
        UInt128 remainder = 0;
        if (high < divisor)
            ResearchTrace.Mark("continued-fraction-boundary-division");
        UInt128 quotient = high < divisor
            ? Wide128.DivRem256(high, low, divisor, out remainder)
            : UInt128.MaxValue;
        (ulong P, ulong Q, ulong OtherP, ulong OtherQ) neighbors;
        if (quotient > limit)
            neighbors = wideNumerator ? (limit, 1, 1, 0) : (1, limit, 0, 1);
        else
        {
            // The Euclidean remainder is narrower than the original divisor.
            ulong k = (ulong)quotient;
            neighbors = wideNumerator
                ? FixedWidth.BoundedNeighbors(divisor, remainder, limit, 1, 0, k, 1)
                : FixedWidth.BoundedNeighbors(divisor, remainder, limit, 0, 1, 1, k);
        }

        ulong bestP = 0, bestQ = 1;
        int exponent = scale + relativeExponent;
        (UInt128 High, UInt128 Low) bestError = default;
        Consider(neighbors.P, neighbors.Q);
        Consider(neighbors.OtherP, neighbors.OtherQ);
        ResearchTrace.Mark("division-wide-boundary");
        return bestP == 0 ? new(true, 0, 0, 0) : CanonicalAlias(bestP, bestQ, exponent, minExponent, fieldBits);

        void Consider(ulong p, ulong q)
        {
            if (p == 0 || q == 0)
                return;
            ResearchTrace.Mark("wide-boundary-candidate");
            var error = BoundaryDistance(high, low, divisor, wideNumerator ? q : p, wideNumerator ? p : q);
            int comparison = bestP == 0
                ? CompareShiftedError(error, binaryShift - Math.Max(0, -relativeExponent), binaryError, q)
                : CompareScaled(error, bestQ, bestError, q);
            if (comparison > 0 || (comparison == 0 && bestP == 0))
                return;

            if (comparison == 0)
            {
                int lowest = CanonicalAlias(p, q, exponent, minExponent, fieldBits).Exponent;
                int bestLowest = CanonicalAlias(bestP, bestQ, exponent, minExponent, fieldBits).Exponent;
                if (lowest > bestLowest || (lowest == bestLowest && (UInt128)p * bestQ >= (UInt128)bestP * q))
                    return;
            }
            (bestP, bestQ, bestError) = (p, q, error);
        }
    }

    // Admission reserves a field in the wide product. The narrow
    // product fits in 192 bits for any 64-bit candidate weight.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static (UInt128 High, UInt128 Low) BoundaryDistance(UInt128 high, UInt128 low, UInt128 divisor,
        ulong wideWeight, ulong narrowWeight)
    {
        var (upper, lower) = ProductByWord(low, wideWeight);
        var shifted = (High: high * wideWeight + upper, Low: lower);
        var narrow = ProductByWord(divisor, narrowWeight);
        if (shifted.High < narrow.High || (shifted.High == narrow.High && shifted.Low < narrow.Low))
            (shifted, narrow) = (narrow, shifted);
        return (shifted.High - narrow.High - (shifted.Low < narrow.Low ? 1u : 0u),
            unchecked(shifted.Low - narrow.Low));
    }

    static TwoExponentResult BestTwoExponents(UInt128 n, UInt128 d, int first, int last, UInt128 binaryError,
        UInt128 bestDen, int binaryShift, ulong limit, int fieldBits, int minExponent, int maxExponent)
    {
        // Best fraction p/q*2^j with p,q <= limit next to n/d, found at the two exponents i0 and i0+1 (i0 = floor
        // log2 of the value). The binary candidate wins ties. A zero denominator uses the separate binary shift.
        (UInt128 High,UInt128 Low) bestDiff=(0,binaryError);
        ulong bestP=0,bestQ=1;
        int bestExp=0,bestDown=0;
        for (int exp=first; exp<=last; exp++)
        {
            int down=Math.Max(0,-exp), up=Math.Max(0,exp);
            int targetNBits = FixedWidth.Length(n) + down, targetDBits = FixedWidth.Length(d) + up;
            if (targetNBits > 128 || targetDBits > 128)
                return default;
            UInt128 targetN=n<<down, targetD=d<<up;
            bool narrow = Math.Max(targetNBits, targetDBits) + fieldBits <= 128;
            var neighbors=FixedWidth.BoundedNeighbors(targetN,targetD,limit);
            Consider(neighbors.P,neighbors.Q);
            Consider(neighbors.OtherP,neighbors.OtherQ);

            void Consider(ulong p, ulong q)
            {
                if (p==0 || q==0) return;
                (UInt128 High, UInt128 Low) diff;
                if (narrow)
                {
                    UInt128 left = targetN * q, right = targetD * p;
                    diff = (0, left >= right ? left - right : right - left);
                }
                else
                    diff = Distance(targetN, q, targetD, p);

                int comparison;
                if (bestP == 0)
                {
                    comparison = bestDen != 0 && fieldBits + down <= 128
                        ? CompareScaled(diff, bestDen, bestDiff, (UInt128)q << down)
                        : CompareShiftedError(diff, binaryShift - down, binaryError, q);
                }
                else
                {
                    // Relative search exponents differ by at most one, so
                    // only one denominator needs at most one additional bit.
                    UInt128 oldWeight = (UInt128)bestQ << Math.Max(0, bestDown - down);
                    UInt128 newWeight = (UInt128)q << Math.Max(0, down - bestDown);
                    comparison = diff.High == 0 && bestDiff.High == 0
                        ? CompareProducts(diff.Low, oldWeight, bestDiff.Low, newWeight)
                        : CompareScaled(diff, oldWeight, bestDiff, newWeight);
                }
                if (comparison>0 || (comparison==0 && bestP==0)) return;
                // A candidate already at a legal exponent has an alias.
                // Compute its canonical exponent only for an upper-bound
                // admission check or to resolve an equal-error candidate.
                if (comparison == 0 || exp > maxExponent)
                {
                    int lowest = CanonicalAlias(p, q, exp, minExponent, fieldBits).Exponent;
                    if (lowest > maxExponent) return;
                    if (comparison == 0)
                    {
                        int bestLowest = CanonicalAlias(bestP, bestQ, bestExp, minExponent, fieldBits).Exponent;
                        if (lowest > bestLowest) return;
                        if (lowest == bestLowest)
                        {
                            int origin=Math.Min(exp,bestExp);
                            if (((UInt128)p*bestQ<<(exp-origin)) >= ((UInt128)bestP*q<<(bestExp-origin))) return;
                        }
                    }
                }
                bestP=p; bestQ=q;
                bestExp=exp;
                bestDiff=diff; bestDown=down;
            }
        }
        return bestP == 0 ? new(true, 0, 0, 0) : CanonicalAlias(bestP, bestQ, bestExp, minExponent, fieldBits);
    }

    // The neighbor recurrence produces reduced fields. Moving powers of
    // two preserves the selected value and requires no further GCD.
    static TwoExponentResult CanonicalAlias(ulong p, ulong q, int exponent, int minExponent, int fieldBits)
    {
        int tp = BitOperations.TrailingZeroCount(p), tq = BitOperations.TrailingZeroCount(q);
        p >>= tp;
        q >>= tq;
        int scale = exponent + tp - tq;
        int lowest = Math.Max(minExponent, scale - (fieldBits - (64 - BitOperations.LeadingZeroCount(p))));
        int shift = scale - lowest;
        return new(true, p << Math.Max(0, shift), q << Math.Max(0, -shift), lowest);
    }

    // Compare diff * 2^shift with binaryError * q, with the common scale
    // cancelled. Equal lengths prove the shifted result fits two limbs.
    static int CompareShiftedError((UInt128 High, UInt128 Low) diff, int shift,
        UInt128 binaryError, ulong q)
    {
        if ((diff.High | diff.Low) == 0) return -1;
        var right = ProductByWord(binaryError,q);
        int leftBits = shift + (diff.High == 0 ? FixedWidth.Length(diff.Low) : 128 + FixedWidth.Length(diff.High));
        int rightBits = right.High == 0 ? FixedWidth.Length(right.Low) : 128 + FixedWidth.Length(right.High);
        if (leftBits != rightBits) return leftBits.CompareTo(rightBits);

        UInt128 high = shift == 0 ? diff.High : shift < 128
            ? (diff.High << shift) | (diff.Low >> (128-shift))
            : diff.Low << (shift - 128);
        UInt128 low = shift < 128 ? diff.Low << shift : 0;
        return high != right.High ? high.CompareTo(right.High) : low.CompareTo(right.Low);
    }

    /// <summary>Fits is false when an operand left the 128-bit range. N is zero when the binary candidate wins.</summary>
    internal readonly record struct TwoExponentResult(bool Fits, ulong N, ulong D, int Exponent);

    static (UInt128 High,UInt128 Low) Distance(UInt128 n,ulong q,UInt128 d,ulong p)
    {
        var a=ProductByWord(n,q);
        var b=ProductByWord(d,p);
        if (a.High<b.High || (a.High==b.High && a.Low<b.Low)) (a,b)=(b,a);
        return (a.High-b.High-(a.Low<b.Low?1u:0u), unchecked(a.Low-b.Low));
    }

    static (UInt128 High,UInt128 Low) ProductByWord(UInt128 a,ulong b)
    {
        UInt128 low=(UInt128)(ulong)a*b;
        UInt128 upper=(a>>64)*b+(low>>64);
        return (upper>>64,(upper<<64)|(ulong)low);
    }

    internal static int CompareScaled((UInt128 High,UInt128 Low) a,UInt128 b,
        (UInt128 High,UInt128 Low) c,UInt128 d)
    {
        if ((a.High|a.Low)==0) return (c.High|c.Low)==0?0:-1;
        if ((c.High|c.Low)==0) return 1;
        int left=(a.High==0?FixedWidth.Length(a.Low):128+FixedWidth.Length(a.High))+FixedWidth.Length(b);
        int right=(c.High==0?FixedWidth.Length(c.Low):128+FixedWidth.Length(c.High))+FixedWidth.Length(d);
        if (left>right+1) return 1;
        if (right>left+1) return -1;
        var x=Scale(a,b);
        var y=Scale(c,d);
        if (x.Top!=y.Top) return x.Top.CompareTo(y.Top);
        return x.Middle!=y.Middle ? x.Middle.CompareTo(y.Middle) : x.Low.CompareTo(y.Low);
    }

    static (UInt128 Top,UInt128 Middle,UInt128 Low) Scale((UInt128 High,UInt128 Low) a,UInt128 b)
    {
        var low=FullProduct(a.Low,b);
        var high=FullProduct(a.High,b);
        UInt128 middle=unchecked(low.High+high.Low);
        return (high.High+(middle<low.High?1u:0u),middle,low.Low);
    }

    internal static int CompareProducts(UInt128 a,UInt128 b,UInt128 c,UInt128 d)
    {
        if (a==0) return c==0?0:-1;
        if (c==0) return 1;
        int left=FixedWidth.Length(a)+FixedWidth.Length(b);
        int right=FixedWidth.Length(c)+FixedWidth.Length(d);
        if (left>right+1) return 1;
        if (right>left+1) return -1;
        if (Math.Max(left,right)<=128)
            return (a*b).CompareTo(c*d);
        var (hiX,loX)=FullProduct(a,b);
        var (hiY,loY)=FullProduct(c,d);
        return hiX==hiY ? loX.CompareTo(loY) : hiX.CompareTo(hiY);
    }

    internal static (UInt128 High,UInt128 Low) FullProduct(UInt128 a,UInt128 b)
    {
        ulong a0=(ulong)a, a1=(ulong)(a>>64), b0=(ulong)b, b1=(ulong)(b>>64);
        UInt128 low=(UInt128)a0*b0, left=(UInt128)a0*b1, right=(UInt128)a1*b0;
        UInt128 middle=(low>>64)+(ulong)left+(ulong)right;
        UInt128 high=(UInt128)a1*b1+(left>>64)+(right>>64)+(middle>>64);
        return (high,(middle<<64)|(ulong)low);
    }
}
