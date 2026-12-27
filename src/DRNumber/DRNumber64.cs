using System.Buffers.Binary;
using System.Numerics;

namespace DRNumber;

[System.Text.Json.Serialization.JsonConverter(typeof(DRNumber64JsonConverter))]
public readonly partial struct DRNumber64 : IEquatable<DRNumber64>, IComparable<DRNumber64>, IAdditionOperators<DRNumber64,DRNumber64,DRNumber64>,
    ISubtractionOperators<DRNumber64,DRNumber64,DRNumber64>, IMultiplyOperators<DRNumber64,DRNumber64,DRNumber64>,
    IDivisionOperators<DRNumber64,DRNumber64,DRNumber64>
{
    const ulong Mode = 1UL << 63, Sign = 1UL << 62, Hidden = 1UL << 51, Limit = (1UL << 28)-1;
    /// <summary>Gets the stored wire word.</summary>
    public ulong Bits { get; }
    /// <summary>Gets whether the value uses the scaled rational encoding.</summary>
    public bool IsRational => (Bits & Mode) != 0;
    private DRNumber64(ulong bits) => Bits = bits;

    // Value = (-1)^negative * n / d * 2^e. n == 0 only for zero. No allocation.
    internal void Parts(out bool negative, out ulong n, out ulong d, out int e)
    {
        negative = (Bits & Sign) != 0;
        if (IsRational)
        {
            e = (int)((Bits >> 56) & 63);
            if (e >= 32) e -= 64;
            n = (Bits >> 28) & Limit;
            d = Bits & Limit;
        }
        else
        {
            int field = (int)((Bits >> 51) & 2047);
            e = Math.Max(1,field) - 1074;
            n = (Bits & (Hidden-1)) + (field == 0 ? 0 : Hidden);
            d = 1;
        }
    }

    /// <summary>Compares the exact numerical values, including equivalent encodings.</summary>
    public int CompareTo(DRNumber64 other)
    {
        if (Bits == other.Bits) return 0;
        Parts(out bool negativeX, out ulong an, out ulong ad, out int ae);
        other.Parts(out bool negativeY, out ulong bn, out ulong bd, out int be);
        int sx = an == 0 ? 0 : negativeX ? -1 : 1;
        int sy = bn == 0 ? 0 : negativeY ? -1 : 1;
        if (sx != sy) return sx < sy ? -1 : 1;
        if (sx == 0) return 0;
        // an/ad*2^ae against bn/bd*2^be, cross-multiplied: at most 52+28 bits per side.
        int magnitude = FixedWidth.CompareScaled((UInt128)an * bd, ae, (UInt128)bn * ad, be);
        return sx < 0 ? -magnitude : magnitude;
    }

    /// <summary>Determines whether the other value is numerically equal, including equivalent encodings.</summary>
    public bool Equals(DRNumber64 other) => CompareTo(other) == 0;
    /// <summary>Determines whether the other value is numerically equal, including equivalent encodings.</summary>
    public override bool Equals(object? obj) => obj is DRNumber64 other && Equals(other);

    // Canonical form (odd coprime n and d, exponent e) is unique per value, so every encoding of a value hashes alike.
    /// <summary>Returns a hash of the numerical value shared by equivalent encodings.</summary>
    public override int GetHashCode()
    {
        Parts(out bool negative, out ulong n, out ulong d, out int e);
        if (n == 0) return 0;
        int tn = BitOperations.TrailingZeroCount(n), td = BitOperations.TrailingZeroCount(d);
        n >>= tn;
        d >>= td;
        e += tn - td;
        if (d != 1)
        {
            ulong g = FixedWidth.Gcd64(n, d);
            if (g != 1) { n /= g; d /= g; }
        }
        return HashCode.Combine(negative, n, d, e);
    }

    /// <summary>Tests numerical equality.</summary>
    public static bool operator ==(DRNumber64 left, DRNumber64 right) => left.Equals(right);
    /// <summary>Tests numerical inequality.</summary>
    public static bool operator !=(DRNumber64 left, DRNumber64 right) => !left.Equals(right);
    /// <summary>Tests whether the left operand is numerically smaller.</summary>
    public static bool operator <(DRNumber64 left, DRNumber64 right) => left.CompareTo(right) < 0;
    /// <summary>Tests whether the left operand is numerically larger.</summary>
    public static bool operator >(DRNumber64 left, DRNumber64 right) => left.CompareTo(right) > 0;
    /// <summary>Tests whether the left operand is numerically smaller or equal.</summary>
    public static bool operator <=(DRNumber64 left, DRNumber64 right) => left.CompareTo(right) <= 0;
    /// <summary>Tests whether the left operand is numerically larger or equal.</summary>
    public static bool operator >=(DRNumber64 left, DRNumber64 right) => left.CompareTo(right) >= 0;

    static DRNumber64 FromValidBits(ulong bits)
    {
        bool isZero = (bits & Mode) == 0 ? (bits & (Sign - 1)) == 0
            : ((bits >> 28) & Limit) == 0;
        return isZero ? default : new(bits);
    }

    /// <summary>Converts the exact Bits source value using BestFraction.</summary>
    public static DRNumber64 FromBits(ulong bits) => TryDecodeBits(bits, out var value)
        ? value : throw new ArgumentException("Reserved encoding", nameof(bits));

    static bool TryDecodeBits(ulong bits, out DRNumber64 value)
    {
        value = default;
        if ((bits & Mode) != 0 ? (bits & Limit) == 0 : ((bits >> 51) & 2047) == 2047)
            return false;
        value = FromValidBits(bits);
        return true;
    }

    /// <summary>Allocates a fixed-width big-endian copy of the stored word.</summary>
    public byte[] ToBytes()
    {
        var bytes = new byte[ByteSize];
        TryWriteBytes(bytes);
        return bytes;
    }

    /// <summary>Converts the exact Bytes source value using BestFraction.</summary>
    public static DRNumber64 FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != ByteSize)
            throw new ArgumentException("Unexpected DRNumber payload length.", nameof(bytes));
        return FromBits(BinaryPrimitives.ReadUInt64BigEndian(bytes));
    }

    /// <summary>Returns the exact value as a reduced signed numerator and positive denominator.</summary>
    public (BigInteger N, BigInteger D) AsFraction()
    {
        int e;
        BigInteger n, d;
        if (IsRational)
        {
            e = (int)((Bits >> 56) & 63);
            if (e >= 32) e -= 64;
            n = (Bits >> 28) & Limit;
            d = Bits & Limit;
        }
        else
        {
            int field = (int)((Bits >> 51) & 2047);
            e = Math.Max(1,field) - 1023 - 51;
            n = (Bits & (Hidden-1)) + (field == 0 ? 0 : Hidden);
            d = 1;
        }
        n <<= Math.Max(e,0);
        d <<= Math.Max(-e,0);
        var gcd = BigInteger.GreatestCommonDivisor(n,d);
        return ((Bits & Sign) == 0 ? n/gcd : -n/gcd, d/gcd);
    }

    // Nearest double up to one rounding (relative error at most 2^-53); no allocation and no ScaleB.
    internal double Approx()
    {
        if (!IsRational) return ToDouble();
        int e = (int)((Bits >> 56) & 63);
        if (e >= 32) e -= 64;
        double ratio = (double)((Bits >> 28) & Limit) / (Bits & Limit)
            * BitConverter.Int64BitsToDouble((long)(e + 1023) << 52);
        return (Bits & Sign) == 0 ? ratio : -ratio;
    }

    /// <summary>Converts to the closest binary64 value using nearest-even rounding.</summary>
    public double ToDouble()
    {
        if (!IsRational)
            return BitConverter.UInt64BitsToDouble(((Bits & Sign) << 1) | ((Bits & (Sign-1)) << 1));
        // Divide the original 28-bit fields exactly as binary64 operands, then scale.
        int e = (int)((Bits >> 56) & 63);
        if (e >= 32) e -= 64;
        double ratio = (double)((Bits >> 28) & Limit) / (Bits & Limit);
        return Math.ScaleB((Bits & Sign) == 0 ? ratio : -ratio,e);
    }

    /// <summary>Converts the exact Double source value using BestFraction.</summary>
    public static DRNumber64 FromDouble(double x)
    {
        if (!double.IsFinite(x)) throw new ArgumentOutOfRangeException(nameof(x));
        if (!Baseline)
        {
            ulong source = BitConverter.DoubleToUInt64Bits(x);
            ulong bits = source >> 1;
            if ((source & 1) == 0)
                return FromValidBits(bits);
            int top = (int)((source >> 52) & 2047) - 1023;
            if (FixedWidth.OutsideRationalEnvelope(top, 60))
            {
                bits += bits & 1;
                if (((bits >> 51) & 2047) == 2047)
                    throw new OverflowException();
                return FromValidBits(bits);
            }
            ResearchTrace.Mark("double-rational-envelope");
        }
        var (n, d) = Conversion.FromDouble(x);
        return FromFraction(n, d);
    }

    static int Log2(BigInteger n, BigInteger d)
    {
        int e = checked((int)(n.GetBitLength()-d.GetBitLength()));
        return e - ((e >= 0 ? n < (d << e) : (n << -e) < d) ? 1 : 0);
    }

    static DRNumber64 Pack(ulong sign, int e, ulong p, ulong q) =>
        new(Mode | sign | ((ulong)(e & 63)<<56) | (p<<28) | q);

    static readonly bool Baseline = AppContext.TryGetSwitch("DRNumber.BigIntegerOnly", out bool enabled) && enabled;

    // With at most 128 bits per input, exact dyadics are always normal.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    static bool TryExact64(ulong n, ulong d, ulong sign, out DRNumber64 result, int scale=0)
    {
        int tn=BitOperations.TrailingZeroCount(n), td=BitOperations.TrailingZeroCount(d);
        n >>= tn;
        d >>= td;
        int power=scale+tn-td, top=BitOperations.Log2(n);
        if (d==1 && top<=51)
        {
            ulong significand=(ulong)n<<(51-top);
            result=new(sign | ((ulong)(power+top+1023)<<51) | (significand-Hidden));
            return true;
        }
        int roomN=27-top, roomD=27-BitOperations.Log2(d);
        int exponent=Math.Max(-32,power-roomN);
        if (roomN>=0 && roomD>=0 && exponent<=Math.Min(31,power+roomD))
        {
            result=Pack(sign,exponent,n<<Math.Max(0,power-exponent),d<<Math.Max(0,exponent-power));
            return true;
        }
        result=default;
        return false;
    }

    internal static bool TryEncodeAccumulated(bool negative, UInt128 n, UInt128 d, int scale,
        Rounding rounding, out DRNumber64 result)
    {
        FixedWidth.Reduce(ref n,ref d);
        var sign = negative ? Sign : 0;
        // Exact packing with a separate scale assumes a normal binary result.
        if (scale >= -896 && scale <= 896 &&
            TryExact128(n,d,sign,out result,scale))
            return true;
        result = default;
        if (FixedWidth.Length(n) + Math.Max(0,scale) > 128 ||
            FixedWidth.Length(d) + Math.Max(0,-scale) > 128)
            return false;
        result = EncodeReduced(n << Math.Max(0,scale),d << Math.Max(0,-scale),sign,rounding==Rounding.Binary);
        return true;
    }

    static bool TryExact128(UInt128 n, UInt128 d, ulong sign, out DRNumber64 result, int scale=0)
    {
        if ((n | d)<=ulong.MaxValue)
            return TryExact64((ulong)n,(ulong)d,sign,out result,scale);
        int tn=(int)UInt128.TrailingZeroCount(n), td=(int)UInt128.TrailingZeroCount(d);
        n >>= tn;
        d >>= td;
        int power=scale+tn-td, top=(int)UInt128.Log2(n);
        if (d==1 && top<=51)
        {
            ulong significand=(ulong)n << (51-top);
            result=new(sign | ((ulong)(power+top+1023)<<51) | (significand-Hidden));
            return true;
        }
        int roomN=27-top, roomD=27-(int)UInt128.Log2(d);
        int exponent=Math.Max(-32,power-roomN);
        if (roomN>=0 && roomD>=0 && exponent<=Math.Min(31,power+roomD))
        {
            result=Pack(sign,exponent,(ulong)n << Math.Max(0,power-exponent),
                         (ulong)d << Math.Max(0,exponent-power));
            return true;
        }
        result=default;
        return false;
    }

    /// <summary>Converts the exact numerator and nonzero denominator using BestFraction.</summary>
    public static DRNumber64 FromFraction(long n, long d) => EncodeInt64(n,d,false);

    /// <summary>Converts the exact numerator and nonzero denominator using the specified rounding policy.</summary>
    public static DRNumber64 FromFraction(long n, long d, Rounding rounding) =>
        EncodeInt64(n,d,rounding == Rounding.Binary);

    static DRNumber64 EncodeInt64(long n, long d, bool fast)
    {
        if (d==0) throw new DivideByZeroException();
        if (n==0) return default;
        if (Baseline) return EncodeFraction(n,d,false,fast);
        ulong sign = (n<0)==(d<0) ? 0 : Sign;
        ulong numerator=FixedWidth.Magnitude(n), denominator=FixedWidth.Magnitude(d);
        if (BitOperations.IsPow2(denominator) &&
            TryExact64(numerator, denominator, sign, out var dyadic))
            return dyadic;
        FixedWidth.Cancel(ref numerator,ref denominator);
        // The unscaled reduced fields already fit the rational layout.
        // The exact packer still selects a binary word for dyadic results.
        if ((numerator | denominator) <= Limit &&
            TryExact64(numerator, denominator, sign, out var exact))
            return exact;
        return EncodeReduced((UInt128)numerator,denominator,sign,fast);
    }

    /// <summary>Succeeds only when n/d is stored without rounding.</summary>
    public static bool TryFromFractionExact(long n, long d, out DRNumber64 result)
    {
        if (d==0) throw new DivideByZeroException();
        result=default;
        if (n==0) return true;
        if (Baseline) return TryFromFractionExact((BigInteger)n,d,out result);
        ulong sign = (n<0)==(d<0) ? 0 : Sign;
        ulong numerator=FixedWidth.Magnitude(n), denominator=FixedWidth.Magnitude(d);
        FixedWidth.Cancel(ref numerator,ref denominator);
        return TryExact64(numerator,denominator,sign,out result);
    }

    /// <summary>Converts the exact numerator and nonzero denominator using BestFraction.</summary>
    public static DRNumber64 FromFraction(BigInteger n, BigInteger d) => EncodeFraction(n,d,false);

    /// <summary>Converts the exact numerator and nonzero denominator using the specified rounding policy.</summary>
    public static DRNumber64 FromFraction(BigInteger n, BigInteger d, Rounding rounding) =>
        EncodeFraction(n,d,false,rounding == Rounding.Binary);

    /// <summary>Succeeds only when n/d is stored without rounding.</summary>
    public static bool TryFromFractionExact(BigInteger n, BigInteger d, out DRNumber64 result)
    {
        if (d.IsZero) throw new DivideByZeroException();
        result = default;
        if (n.IsZero) return true;
        ulong sign = n.Sign == d.Sign ? 0 : Sign;
        n = BigInteger.Abs(n);
        d = BigInteger.Abs(d);
        if (!Baseline && n.GetBitLength()<=128 && d.GetBitLength()<=128)
        {
            UInt128 numerator=(UInt128)n, denominator=(UInt128)d;
            FixedWidth.Reduce(ref numerator,ref denominator);
            return TryExact128(numerator,denominator,sign,out result);
        }
        var gcd = BigInteger.GreatestCommonDivisor(n,d);
        if (!gcd.IsOne) { n /= gcd; d /= gcd; }
        if (n.GetBitLength() <= 128 && d.GetBitLength() <= 128)
            return TryExact128((UInt128)n,(UInt128)d,sign,out result);
        // Both policies return every exact representation before searching
        // for approximations. Only equality can succeed here.
        DRNumber64 rounded;
        try { rounded = EncodeReduced(n,d,sign,!Baseline); }
        catch (OverflowException) { return false; }
        var (rn,rd) = rounded.AsFraction();
        if (rd != d || BigInteger.Abs(rn) != n) return false;
        result = rounded;
        return true;
    }

    static DRNumber64 EncodeFraction(BigInteger n, BigInteger d, bool reduced, bool fast = false)
    {
        if (d.IsZero) { ResearchTrace.Mark("divide-by-zero"); throw new DivideByZeroException(); }
        if (n.IsZero) { ResearchTrace.Mark("zero-ingress"); return default; }
        ulong sign = n.Sign == d.Sign ? 0 : Sign;
        n=BigInteger.Abs(n);
        d=BigInteger.Abs(d);
        if (!Baseline && n.GetBitLength()<=128 && d.GetBitLength()<=128)
        {
            UInt128 pn=(UInt128)n, pd=(UInt128)d;
            if (!reduced) FixedWidth.Reduce(ref pn,ref pd);
            return EncodeReduced(pn,pd,sign,fast);
        }
        if (!reduced)
        {
            var gcd=BigInteger.GreatestCommonDivisor(n,d);
            if (!gcd.IsOne) { n/=gcd; d/=gcd; }
        }
        return EncodeReduced(n,d,sign,fast);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    static DRNumber64 EncodeReduced(UInt128 n, UInt128 d, ulong sign, bool fast)
    {
        if (TryExact128(n,d,sign,out var exact)) { ResearchTrace.Mark("fixed-exact"); return exact; }
        if (n <= ulong.MaxValue && d <= ulong.MaxValue)
        {
            if (fast) return RoundBinary(n,d,sign);
            if (!Baseline && TryBestSmall(n,d,sign,out var best)) { ResearchTrace.Mark("fixed-small-window"); return best; }
        }
        else if (!Baseline && TryEncodeWide(n,d,sign,fast,out var wide)) { ResearchTrace.Mark("fixed-wide"); return wide; }
        return EncodeReduced((BigInteger)n,(BigInteger)d,sign,fast);
    }

    // Reduced n/d with operands up to 128 bits and a value in [2^-32, 2^31): the binary candidate comes from one
    // 256-by-128-bit division and the two-exponent search compares 256-bit distances. False sends the caller on.
    static bool TryEncodeWide(UInt128 n, UInt128 d, ulong sign, bool fast, out DRNumber64 result)
    {
        result=default;
        int i0=FixedWidth.Length(n)-FixedWidth.Length(d);
        if (i0>=0 ? n<(d<<i0) : (n<<-i0)<d) i0--;
        if (i0<-32 || i0>31) return false;
        int up=51-i0, e=i0;
        UInt128 m=Wide128.DivRem256(n>>(128-up),n<<up,d,out var remainder);
        UInt128 error=remainder, complement=d-remainder;
        if (remainder>complement || (remainder==complement && (m&1)!=0)) { m++; error=complement; }
        if (m==2*(UInt128)Hidden) { m>>=1; e++; }
        var binary=FromValidBits(sign | ((ulong)(e+1023)<<51) | ((ulong)m-Hidden));
        if (fast || error==0) { result=binary; return true; }
        ResearchTrace.Mark("fixed-wide-window-attempt");
        var best=WideSearch.TryBestTwoExponents(n,d,i0,error,UInt128.One<<up,Limit,28,-32,31);
        if (!best.Fits) return false;
        ResearchTrace.Mark("fixed-wide-window-selected");
        result=best.N==0 ? binary : Pack(sign,best.Exponent,best.N,best.D);
        return true;
    }

    // Best fraction for a reduced ratio with 64-bit operands, found with four bounded-fraction searches instead of
    // one per exponent. Let v = n/d and i = floor(log2 v). A value p/q*2^j (p,q <= Limit) that lies next to v can be
    // rewritten as p'/q'*2^i or p'/q'*2^(i+1) with p',q' <= Limit, so those two exponents see every candidate.
    // The encoding is then the one the exponent scan would find first: the lowest exponent whose coprime fields fit.
    // Returns false (caller falls back to the full scan) when v is near the ends of the exponent range.
    static bool TryBestSmall(UInt128 n, UInt128 d, ulong sign, out DRNumber64 result)
    {
        result=default;
        int i0=FixedWidth.Length(n)-FixedWidth.Length(d);
        if (i0>=0 ? n<(d<<i0) : (n<<-i0)<d) i0--;
        if (i0<-32 || i0>31) return false;

        // Binary candidate: m*2^(i0-51), error/d in units of its last place. n<<up needs at most 116 bits.
        int up=51-i0, e=i0;
        var (m,remainder)=UInt128.DivRem(n<<up,d);
        UInt128 error=remainder;
        if (2*remainder>d || (2*remainder==d && (m&1)!=0)) { m++; error=d-remainder; }
        if (m==2*(UInt128)Hidden) { m>>=1; e++; }
        ulong binary=sign | ((ulong)(e+1023)<<51) | ((ulong)m-Hidden);
        if (error==0) { result=FromValidBits(binary); return true; }

        UInt128 bestDiff=error, bestDen=UInt128.One<<up;
        ulong bestP=0, bestQ=1;
        int bestExp=0, bestJ=0, bestE=0;
        ulong bestPo=0, bestQo=0;
        for (int exp=i0; exp<=i0+1; exp++)
        {
            int down=Math.Max(0,-exp);
            UInt128 targetN=n<<down, targetD=d<<Math.Max(0,exp);
            var (p0,q0,p1,q1)=FixedWidth.BoundedNeighbors(targetN,targetD,Limit);
            Consider(p0,q0);
            Consider(p1,q1);

            void Consider(ulong p, ulong q)
            {
                if (p==0 || q==0) return;
                UInt128 left=targetN*q, right=targetD*p;
                UInt128 diff=left>=right ? left-right : right-left;
                UInt128 den=(UInt128)q<<down;
                int comparison=WideSearch.CompareProducts(diff,bestDen,bestDiff,den);
                if (comparison>0 || (comparison==0 && bestP==0)) return;
                int tp=BitOperations.TrailingZeroCount(p), tq=BitOperations.TrailingZeroCount(q);
                ulong po=p>>tp, qo=q>>tq;
                int canonical=exp+tp-tq;
                int lowest=Math.Max(-32,canonical-(28-(64-BitOperations.LeadingZeroCount(po))));
                if (lowest>31) return;   // only possible at exp = 32: not representable
                if (comparison==0)
                {
                    if (lowest>bestJ) return;
                    if (lowest==bestJ)
                    {
                        int origin=Math.Min(exp,bestExp);
                        if (((UInt128)p*bestQ<<(exp-origin)) >= ((UInt128)bestP*q<<(bestExp-origin))) return;
                    }
                }
                bestP=p; bestQ=q; bestExp=exp; bestJ=lowest; bestE=canonical; bestPo=po; bestQo=qo;
                bestDiff=diff; bestDen=den;
            }
        }
        if (bestP==0) { result=FromValidBits(binary); return true; }
        int shift=bestE-bestJ;
        result=Pack(sign,bestJ,bestPo<<Math.Max(0,shift),bestQo<<Math.Max(0,-shift));
        return true;
    }

    // Nearest binary value of n/d, ties to even, with 64-bit operands and a single UInt128 division.
    // The ratio lies in (2^-64, 2^64), so the result is always a normal number.
    static DRNumber64 RoundBinary(UInt128 n, UInt128 d, ulong sign)
    {
        int s = 54 - (FixedWidth.Length(n) - FixedWidth.Length(d));
        // q = floor(n*2^s/d) lies in [2^53, 2^55): 54 or 55 significant bits.
        var (q, remainder) = UInt128.DivRem(s >= 0 ? n << s : n, s >= 0 ? d : d << -s);
        int length = FixedWidth.Length(q);
        int e = length - 1 - s;
        int drop = length - 52;
        var half = UInt128.One << (drop - 1);
        var rest = q & ((half << 1) - 1);
        var m = q >> drop;
        if (rest > half || (rest == half && (remainder != 0 || (m & 1) != 0))) m++;
        if (m == 2 * (UInt128)Hidden) { m >>= 1; e++; }
        return FromValidBits(sign | ((ulong)(e + 1023) << 51) | ((ulong)m - Hidden));
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static DRNumber64 EncodeReduced(BigInteger n, BigInteger d, ulong sign, bool fast)
    {
        ResearchTrace.Mark(Baseline ? "big-integer-only" : "big-integer-fallback");
        int log = Log2(n,d);
        int e = Math.Max(log,-1022);
        int shift = e-51;
        int up=Math.Max(0,-shift);
        BigInteger unitD=BigInteger.One << up;
        var scaledN=n << up;
        var scaledD = d << Math.Max(0,shift);
        var m = BigInteger.DivRem(scaledN,scaledD,out var error);
        if (2*error > scaledD || (2*error == scaledD && !m.IsEven))
        {
            m++;
            error = scaledD-error;
        }
        if (m == 2*Hidden) { m >>= 1; e++; }
        if (e > 1023) { ResearchTrace.Mark("overflow"); throw new OverflowException(); }
        ulong bits = sign | (m < Hidden ? (ulong)m : ((ulong)(e+1023)<<51) | ((ulong)m-Hidden));
        if (error.IsZero) { ResearchTrace.Mark("binary-exact"); return FromValidBits(bits); }

        int first = -32, last = Math.Min(31,Log2(scaledN+error,d << up)+28);
        var low=scaledN-error;
        if (low > 0) first = Math.Max(first,Log2(low,d << up)-27);
        if (first > last) { ResearchTrace.Mark("binary-only"); return FromValidBits(bits); }

        int tn = (int)BigInteger.TrailingZeroCount(n), td = (int)BigInteger.TrailingZeroCount(d);
        var oddN = n >> tn;
        var oddD = d >> td;
        int roomN = 28-(int)oddN.GetBitLength(), roomD = 28-(int)oddD.GetBitLength();
        int power = tn-td;
        int exact = Math.Max(first,power-roomN);
        if (roomN >= 0 && roomD >= 0 && exact <= Math.Min(last,power+roomD))
            return Pack(sign,exact,(ulong)oddN << Math.Max(0,power-exact),(ulong)oddD << Math.Max(0,exact-power));
        if (fast) return FromValidBits(bits);

        if (!Baseline && CertifiedWindow.TryNearest(n, d, log, 28, -32, error, unitD, out var selected))
        {
            ResearchTrace.Mark("certified-window");
            return selected.N == 0 ? FromValidBits(bits) : Pack(sign, selected.E, selected.N, selected.D);
        }

        if (WideSearch.TryFind(n,d,first,last,error,unitD,Limit,out var winner))
        {
            ResearchTrace.Mark("bounded-exponent-sweep");
            return winner.N==0 ? FromValidBits(bits) : Pack(sign,winner.Exponent,winner.N,winner.D);
        }

        ResearchTrace.Mark("big-integer-exponent-sweep");
        for (int j=first; j<=last; j++)
        {
            int down = Math.Max(0,-j);
            BigInteger targetN = n << down, targetD = d << Math.Max(0,j);
            ulong bestLocalN = 0, bestLocalD = 1;
            void Consider(ulong p, ulong q)
            {
                if (p==0 || q==0) return;
                var diff = BigInteger.Abs(targetN*q-targetD*p);
                var den = (BigInteger)q << down;
                int comparison = (diff * unitD).CompareTo(error * den);
                if (comparison > 0 || (comparison == 0 &&
                    (bestLocalN == 0 || (UInt128)p * bestLocalD >= (UInt128)bestLocalN * q)))
                    return;
                bestLocalN = p;
                bestLocalD = q;
                error=diff;
                unitD=den;
                bits=Pack(sign,j,p,q).Bits;
            }
            var pair=FixedWidth.BoundedNeighbors(targetN,targetD,Limit);
            Consider(pair.P,pair.Q);
            Consider(pair.OtherP,pair.OtherQ);
        }
        return FromValidBits(bits);
    }

    static BigInteger IntegerRoot(BigInteger x)
    {
        if (x < 0) throw new ArithmeticException("Negative square root");
        if (x <= 1) return x;
        var guess = BigInteger.One << (int)((x.GetBitLength()+1)/2);
        while (true)
        {
            var next = (guess + x/guess) >> 1;
            if (next >= guess) return guess;
            guess = next;
        }
    }

    /// <summary>Returns the nonnegative square root, using the default rounding policy.</summary>
    public DRNumber64 Sqrt()
    {
        var (n,d) = AsFraction();
        var a = IntegerRoot(n);
        var b = IntegerRoot(d);
        if (a*a == n && b*b == d) return FromFraction(a,b);
        int exponent = Log2(n,d) >> 1;
        for (int precision=80; ; precision*=2)
        {
            int shift = precision-exponent;
            var lower = IntegerRoot((n << Math.Max(0,2*shift)) / (d << Math.Max(0,-2*shift)));
            var denominator = BigInteger.One << Math.Max(0,shift);
            int up = Math.Max(0,-shift);
            var left = FromFraction(lower << up,denominator);
            var right = FromFraction((lower+1) << up,denominator);
            if (left.Bits == right.Bits) return left;
        }
    }

    // Extract a ratio with at most 64 bits per field. Products then fit in UInt128.
    bool TrySmallRatio(out ulong n, out ulong d)
    {
        int exponent;
        if (IsRational)
        {
            exponent = (int)((Bits >> 56) & 63);
            if (exponent >= 32) exponent -= 64;
            n = (Bits >> 28) & Limit;
            d = Bits & Limit;
        }
        else
        {
            int field = (int)((Bits >> 51) & 2047);
            n = (Bits & (Hidden - 1)) + (field == 0 ? 0 : Hidden);
            d = 1;
            if (n == 0)
                return true;
            int trailing = BitOperations.TrailingZeroCount(n);
            n >>= trailing;
            exponent = Math.Max(1, field) - 1074 + trailing;
            if (exponent < -63 || exponent > BitOperations.LeadingZeroCount(n))
                return false;
            n <<= Math.Max(0, exponent);
            d <<= Math.Max(0, -exponent);
            return true;
        }
        if (n == 0) { d=1; return true; }
        int tn=BitOperations.TrailingZeroCount(n), td=BitOperations.TrailingZeroCount(d);
        n >>= tn;
        d >>= td;
        exponent += tn-td;
        if (exponent > BitOperations.LeadingZeroCount(n) || -exponent > BitOperations.LeadingZeroCount(d))
            return false;
        n <<= Math.Max(0,exponent);
        d <<= Math.Max(0,-exponent);
        return true;
    }

    enum Operation { Add, Multiply, Divide }

    // Exact value of x op y as n/den (not reduced) when both operands are small ratios. n == 0 means zero.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    static bool TrySmallFraction(DRNumber64 x, DRNumber64 y, Operation op, out UInt128 n, out UInt128 den, out ulong sign)
    {
        n=0; den=1; sign=0;
        if (Baseline || !x.TrySmallRatio(out var a,out var b) || !y.TrySmallRatio(out var c,out var d))
            return false;
        sign=(x.Bits^y.Bits)&Sign;
        if (op==Operation.Add)
        {
            UInt128 left=b==d ? a : (UInt128)a*d;
            UInt128 right=b==d ? c : (UInt128)c*b;
            if (sign==0 && UInt128.MaxValue-left < right) return false;
            n=sign==0 ? left+right : left>=right ? left-right : right-left;
            sign=(left>=right ? x.Bits : y.Bits)&Sign;
            den=b==d ? b : (UInt128)b*d;
        }
        else
        {
            if (op==Operation.Divide)
            {
                if (c==0) throw new DivideByZeroException();
                (c,d)=(d,c);
            }
            if (a==0 || c==0) return true;
            if (((a | b | c | d) >> 32) != 0)
            {
                FixedWidth.Cancel(ref a,ref d);
                FixedWidth.Cancel(ref c,ref b);
            }
            n=(UInt128)a*c;
            den=(UInt128)b*d;
        }
        return true;
    }

    static bool TrySmall(DRNumber64 x, DRNumber64 y, Operation op, bool fast, out DRNumber64 result)
    {
        result=default;
        if (!TrySmallFraction(x,y,op,out var n,out var den,out var sign)) return false;
        ResearchTrace.Mark("arithmetic-small-ratio");
        if (n==0) return true;
        if (n==den)
        {
            result=new(sign | ((ulong)1023 << 51));
            return true;
        }
        FixedWidth.Reduce(ref n,ref den);
        result=EncodeReduced(n,den,sign,fast);
        return true;
    }

    static bool TryBinary(DRNumber64 x, DRNumber64 y, bool multiply, out DRNumber64 result)
    {
        result=default;
        if (x.IsRational || y.IsRational) return false;
        const int fraction=51, bias=1023;
        int ex=(int)((x.Bits & (Sign-1))>>fraction);
        int ey=(int)((y.Bits & (Sign-1))>>fraction);
        UInt128 nx=(x.Bits & (Hidden-1))+(ex==0 ? 0 : Hidden);
        UInt128 ny=(y.Bits & (Hidden-1))+(ey==0 ? 0 : Hidden);
        if (!multiply && nx==0) { result=y; return true; }
        if (!multiply && ny==0) { result=x; return true; }
        var sign=(x.Bits^y.Bits)&Sign;
        bool subtract=sign!=0;
        if (!multiply && FixedWidth.TryAdd64((ulong)nx,Math.Max(1,ex)-bias-fraction,
            (ulong)ny,Math.Max(1,ey)-bias-fraction,subtract,out var narrow,out var negative))
        {
            result=narrow==0 ? default : new(narrow|((negative ? y.Bits : x.Bits)&Sign));
            return true;
        }
        if (!FixedWidth.TryBinary(nx,Math.Max(1,ex)-bias-fraction,
            ny,Math.Max(1,ey)-bias-fraction,subtract,multiply,bias,fraction,60,out var word,out var flipped))
            return false;
        if (word!=0)
        {
            if (!multiply) sign=(flipped ? y.Bits : x.Bits)&Sign;
            result=new((ulong)word|sign);
        }
        return true;
    }

    /// <summary>Adds the operands using BestFraction.</summary>
    public static DRNumber64 operator +(DRNumber64 x, DRNumber64 y) => Add(x,y,false);
    /// <summary>Subtracts the right operand using BestFraction.</summary>
    public static DRNumber64 operator -(DRNumber64 x, DRNumber64 y) => Add(x,FromValidBits(y.Bits ^ Sign),false);
    /// <summary>Multiplies the operands using BestFraction.</summary>
    public static DRNumber64 operator *(DRNumber64 x, DRNumber64 y) => Multiply(x,y,false);
    /// <summary>Divides the operands using BestFraction.</summary>
    public static DRNumber64 operator /(DRNumber64 x, DRNumber64 y) => Divide(x,y,false);

    /// <summary>Arithmetic with an explicit rounding policy. Exact results are identical in every policy.</summary>
    public static DRNumber64 Add(DRNumber64 x, DRNumber64 y, Rounding rounding) => Add(x,y,rounding == Rounding.Binary);
    /// <summary>Returns the difference using the selected rounding policy.</summary>
    public static DRNumber64 Subtract(DRNumber64 x, DRNumber64 y, Rounding rounding) =>
        Add(x,FromValidBits(y.Bits ^ Sign),rounding == Rounding.Binary);
    /// <summary>Returns the product using the selected rounding policy.</summary>
    public static DRNumber64 Multiply(DRNumber64 x, DRNumber64 y, Rounding rounding) => Multiply(x,y,rounding == Rounding.Binary);
    /// <summary>Returns the quotient using the selected rounding policy.</summary>
    public static DRNumber64 Divide(DRNumber64 x, DRNumber64 y, Rounding rounding) => Divide(x,y,rounding == Rounding.Binary);

    static int RationalScale(ulong bits) => ((int)((bits >> 56) & 63) ^ 32) - 32;

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    static bool HasSharedDenominator(DRNumber64 x, DRNumber64 y) =>
        (x.Bits & y.Bits & Mode) != 0 &&
        ((x.Bits ^ y.Bits) & Limit) == 0 && !Baseline;

    static bool TryAddSharedDenominator(DRNumber64 x, DRNumber64 y, out DRNumber64 result, bool roundBinary = false)
    {
        result = default;
        int ex = RationalScale(x.Bits), ey = RationalScale(y.Bits);
        int shift = ex - ey;
        const int maxShift = 4;
        if ((uint)(shift + maxShift) > 2 * maxShift)
        {
            ResearchTrace.Mark("rational-add-shared-scale-rejected");
            return false;
        }

        // Each shifted field uses at most 28 + 4 bits. The sum has one more bit.
        ulong a = (ulong)((x.Bits >> 28) & Limit) << Math.Max(0, shift);
        ulong b = (ulong)((y.Bits >> 28) & Limit) << Math.Max(0, -shift);
        var sign = x.Bits & Sign;
        ulong numerator;
        if (((x.Bits ^ y.Bits) & Sign) == 0)
            numerator = a + b;
        else if (a >= b)
            numerator = a - b;
        else
        {
            numerator = b - a;
            sign = y.Bits & Sign;
        }

        if (numerator == 0)
        {
            ResearchTrace.Mark("rational-add-shared-zero");
            return true;
        }

        ulong denominator = (ulong)(x.Bits & Limit);
        FixedWidth.Cancel(ref numerator, ref denominator);
        int scale = Math.Min(ex, ey);
        if (TryExact64(numerator, denominator, sign, out result, scale))
        {
            ResearchTrace.Mark("rational-add-shared-exact");
            return true;
        }

        ResearchTrace.Mark("rational-add-shared-inexact");
        if (!roundBinary)
            return false;

        // A shared rational sum is normal and its numerator is narrower
        // than the binary significand. Round the reduced ratio once.
        int top = scale + BinaryQuotient.FloorLog(numerator, denominator);
        result = FromValidBits(BinaryQuotient.Round64(numerator, denominator, scale, top, out _) | sign);
        ResearchTrace.Mark("rational-add-shared-binary");
        return true;
    }

    static DRNumber64 Add(DRNumber64 x, DRNumber64 y, bool fast)
    {
        if (TryBinary(x,y,false,out var binary)) return binary;
        if (HasSharedDenominator(x, y) && TryAddSharedDenominator(x, y, out var shared, fast)) return shared;
        if (TrySmall(x,y,Operation.Add,fast,out var exact)) return exact;
        ResearchTrace.Mark("arithmetic-big-integer");
        var (a,b)=x.AsFraction(); var (c,d)=y.AsFraction();
        return b==d ? EncodeFraction(a+c,b,false,fast) : EncodeFraction(a*d+c*b,b*d,false,fast);
    }

    static DRNumber64 Multiply(DRNumber64 x, DRNumber64 y, bool fast)
    {
        if (TryBinary(x,y,true,out var binary)) return binary;
        if (TryRationalProduct(x,y,false,out var rational)) return rational;
        if (TryMixedPowerOfTwo(x, y, false, out var mixed)) return mixed;
        if (TrySmall(x,y,Operation.Multiply,fast,out var exact)) return exact;
        ResearchTrace.Mark("arithmetic-big-integer");
        var (a,b)=x.AsFraction(); var (c,d)=y.AsFraction();
        var (n,den)=FixedWidth.MultiplyReduced(a,b,c,d);
        return EncodeFraction(n,den,true,fast);
    }

    static bool TryMixedPowerOfTwo(DRNumber64 x, DRNumber64 y, bool divide, out DRNumber64 result)
    {
        result = default;
        if (((x.Bits ^ y.Bits) & Mode) == 0 || Baseline)
            return false;

        ResearchTrace.Mark("mixed-power-attempt");
        bool binaryFirst = (x.Bits & Mode) == 0;
        ulong binary = binaryFirst ? x.Bits : y.Bits;
        int field = (int)((binary >> 51) & 2047);
        if (field == 0 || (binary & (Hidden - 1)) != 0)
            return false;

        ulong rational = binaryFirst ? y.Bits : x.Bits;
        ulong numerator = (ulong)((rational >> 28) & Limit);
        ulong denominator = (ulong)(rational & Limit);
        int binaryScale = field - 1023;
        int rationalScale = RationalScale(rational);
        int scale = binaryScale + rationalScale;
        if (divide)
        {
            if (binaryFirst)
            {
                (numerator, denominator) = (denominator, numerator);
                scale = binaryScale - rationalScale;
            }
            else
                scale = rationalScale - binaryScale;
        }

        // The exact packer assumes a normal result if the ratio is dyadic.
        const int maxScale = 1023 - 28 - 1;
        if (scale < -maxScale || scale > maxScale)
            return false;

        FixedWidth.Cancel(ref numerator, ref denominator);
        bool exact = TryExact64(numerator, denominator, (x.Bits ^ y.Bits) & Sign, out result, scale);
        ResearchTrace.Mark(exact ? "mixed-power-exact" : "mixed-power-inexact");
        return exact;
    }

    static bool TryDivideBinary(DRNumber64 x, DRNumber64 y, bool fast, out DRNumber64 result)
    {
        result = default;
        if (Baseline || x.Bits == 0 || y.Bits == 0)
            return false;

        int ex = (int)((x.Bits >> 51) & 2047);
        int ey = (int)((y.Bits >> 51) & 2047);
        ulong numerator = (x.Bits & (Hidden - 1)) | (ex == 0 ? 0 : Hidden);
        ulong denominator = (y.Bits & (Hidden - 1)) | (ey == 0 ? 0 : Hidden);
        int scale = Math.Max(1, ex) - Math.Max(1, ey);
        int log = (ex != 0 && ey != 0) ? (numerator < denominator ? -1 : 0)
            : BinaryQuotient.FloorLog(numerator, denominator);
        int top = scale + log;
        ulong sign = (x.Bits ^ y.Bits) & Sign;
        bool outside = FixedWidth.OutsideRationalEnvelope(top, 60);
        if (!outside)
        {
            int tn = BitOperations.TrailingZeroCount(numerator), td = BitOperations.TrailingZeroCount(denominator);
            numerator >>= tn;
            denominator >>= td;
            scale += tn - td;
            if (fast || (numerator | denominator) <= Limit || denominator == 1)
            {
                if (numerator != 1 && denominator != 1)
                    FixedWidth.Cancel(ref numerator, ref denominator);
                if (((numerator | denominator) <= Limit || denominator == 1) &&
                    TryExact64(numerator, denominator, sign, out result, scale))
                {
                    ResearchTrace.Mark("division-exact");
                    return true;
                }
                ResearchTrace.Mark("division-exact-rejected");
            }

            // Preserve the incumbent compact kernel when the scale fits in
            // two machine words and both of its search exponents are legal.
            if (!fast && top is >= -32 and < 31 &&
                scale <= BitOperations.LeadingZeroCount(numerator) &&
                -scale <= BitOperations.LeadingZeroCount(denominator))
            {
                ulong n = numerator << Math.Max(0, scale), d = denominator << Math.Max(0, -scale);
                ResearchTrace.Mark("division-compact-search");
                return TryBestSmall(n, d, sign, out result);
            }
        }

        if (outside) ResearchTrace.Mark("division-envelope");
        ulong word = BinaryQuotient.Round64(numerator, denominator, scale, top, out var error);
        if (!fast && !outside && error != 0)
        {
            var best = WideSearch.TryBestScaledQuotient(numerator, denominator, scale, top,
                error, 51, Limit, 28, -32, 31);
            if (!best.Fits)
            {
                ResearchTrace.Mark("division-search-rejected");
                return false;
            }

            ResearchTrace.Mark("division-search");
            result = best.N == 0 ? FromValidBits(word | sign) : Pack(sign, best.Exponent, best.N, best.D);
            return true;
        }

        if (!outside) ResearchTrace.Mark(error == 0 ? "division-exact" : "division-binary");
        result = FromValidBits(word | sign);
        return true;
    }

    static DRNumber64 Divide(DRNumber64 x, DRNumber64 y, bool fast)
    {
        if (((x.Bits | y.Bits) & Mode) == 0)
        {
            if (TryDivideBinary(x, y, fast, out var binary)) return binary;
        }
        else if ((x.Bits & y.Bits & Mode) != 0)
        {
            if (TryRationalProduct(x, y, true, out var rational)) return rational;
        }
        else if (TryMixedPowerOfTwo(x, y, true, out var mixed))
            return mixed;
        if (TrySmall(x,y,Operation.Divide,fast,out var exact)) return exact;
        ResearchTrace.Mark("arithmetic-big-integer");
        var (a,b)=x.AsFraction(); var (c,d)=y.AsFraction();
        var (n,den)=FixedWidth.MultiplyReduced(a,b,d,c);
        return EncodeFraction(n,den,true,fast);
    }

    static bool TryRationalProduct(DRNumber64 x, DRNumber64 y, bool divide, out DRNumber64 value)
    {
        value=default;
        if (Baseline || (x.Bits & y.Bits & Mode)==0) return false;
        ulong a = (ulong)((x.Bits >> 28) & Limit), b = (ulong)(x.Bits & Limit);
        ulong c = (ulong)((y.Bits >> 28) & Limit), d = (ulong)(y.Bits & Limit);
        int ex = RationalScale(x.Bits), ey = RationalScale(y.Bits);
        int scale = divide ? ex - ey : ex + ey;
        FixedWidth.MultiplyFields(a, b, divide ? d : c, divide ? c : d,
            ref scale, out var numerator, out var denominator);
        bool exact = TryExact128(numerator, denominator, (x.Bits ^ y.Bits) & Sign, out value, scale);
        ResearchTrace.Mark(exact ? "rational-product-exact" : "rational-product-inexact");
        return exact;
    }

    // Exact-or-fail arithmetic: false (and default) when the result would have to be rounded.
    /// <summary>Attempts to represent the exact sum without rounding.</summary>
    public static bool TryAddExact(DRNumber64 x, DRNumber64 y, out DRNumber64 result) =>
        TryExact(x,y,Operation.Add,out result);
    /// <summary>Attempts to represent the exact difference without rounding.</summary>
    public static bool TrySubtractExact(DRNumber64 x, DRNumber64 y, out DRNumber64 result) =>
        TryExact(x,FromValidBits(y.Bits ^ Sign),Operation.Add,out result);
    /// <summary>Attempts to represent the exact product without rounding.</summary>
    public static bool TryMultiplyExact(DRNumber64 x, DRNumber64 y, out DRNumber64 result) =>
        TryExact(x,y,Operation.Multiply,out result);
    /// <summary>Attempts to represent the exact quotient without rounding.</summary>
    public static bool TryDivideExact(DRNumber64 x, DRNumber64 y, out DRNumber64 result) =>
        TryExact(x,y,Operation.Divide,out result);

    /// <summary>Returns the exact sum or throws when it cannot be represented.</summary>
    public static DRNumber64 AddExact(DRNumber64 x, DRNumber64 y) =>
        TryAddExact(x,y,out var r) ? r : throw new InexactResultException();
    /// <summary>Returns the exact difference or throws when it cannot be represented.</summary>
    public static DRNumber64 SubtractExact(DRNumber64 x, DRNumber64 y) =>
        TrySubtractExact(x,y,out var r) ? r : throw new InexactResultException();
    /// <summary>Returns the exact product or throws when it cannot be represented.</summary>
    public static DRNumber64 MultiplyExact(DRNumber64 x, DRNumber64 y) =>
        TryMultiplyExact(x,y,out var r) ? r : throw new InexactResultException();
    /// <summary>Returns the exact quotient or throws when it cannot be represented.</summary>
    public static DRNumber64 DivideExact(DRNumber64 x, DRNumber64 y) =>
        TryDivideExact(x,y,out var r) ? r : throw new InexactResultException();

    static bool TryExact(DRNumber64 x, DRNumber64 y, Operation op, out DRNumber64 result)
    {
        if (op == Operation.Add && HasSharedDenominator(x, y) && TryAddSharedDenominator(x, y, out result))
            return true;
        // A product or quotient of rational fields fits UInt128 before scaling.
        // Its binary exponent stays in the normal range, so failure means inexact.
        if (!Baseline && op!=Operation.Add && (x.Bits & y.Bits & Mode)!=0)
            return TryRationalProduct(x,y,op==Operation.Divide,out result);
        if (TrySmallFraction(x,y,op,out var n,out var den,out var sign))
        {
            result=default;
            if (n==0) return true;
            // TryExact128 is complete for reduced fractions up to 128 bits.
            FixedWidth.Reduce(ref n,ref den);
            return TryExact128(n,den,sign,out result);
        }
        var (a,b)=x.AsFraction(); var (c,d)=y.AsFraction();
        switch (op)
        {
            case Operation.Add: return TryFromFractionExact(b==d ? a+c : a*d+c*b,b==d ? b : b*d,out result);
            case Operation.Multiply: return TryFromFractionExact(a*c,b*d,out result);
            default:
                if (c.IsZero) throw new DivideByZeroException();
                return TryFromFractionExact(a*d,b*c,out result);
        }
    }
}
