using System.Buffers.Binary;
using System.Numerics;

namespace DRNumber;

[System.Text.Json.Serialization.JsonConverter(typeof(DRNumber128JsonConverter))]
public readonly partial struct DRNumber128 : IEquatable<DRNumber128>, IComparable<DRNumber128>, IAdditionOperators<DRNumber128,DRNumber128,DRNumber128>,
    ISubtractionOperators<DRNumber128,DRNumber128,DRNumber128>, IMultiplyOperators<DRNumber128,DRNumber128,DRNumber128>,
    IDivisionOperators<DRNumber128,DRNumber128,DRNumber128>
{
    const int FractionBits = 111, Bias = 16383, BinaryExponentMask = 32767;
    const int RationalBits = 58, RationalExponentMask = 1023;
    static readonly UInt128 Mode = UInt128.One << 127;
    static readonly UInt128 Sign = UInt128.One << 126;
    static readonly UInt128 Hidden = UInt128.One << FractionBits;
    static readonly BigInteger BigHidden = (BigInteger)Hidden;
    const ulong Limit = (1UL << RationalBits) - 1;

    /// <summary>Gets the stored wire word.</summary>
    public UInt128 Bits { get; }
    /// <summary>Gets whether the value uses the scaled rational encoding.</summary>
    public bool IsRational => (Bits & Mode) != 0;
    private DRNumber128(UInt128 bits) => Bits = bits;

    // Value = (-1)^negative * n / d * 2^e. n == 0 only for zero. No allocation.
    internal void Parts(out bool negative, out UInt128 n, out ulong d, out int e)
    {
        negative = (Bits & Sign) != 0;
        if (IsRational)
        {
            e = (int)((Bits >> (2 * RationalBits)) & RationalExponentMask);
            if (e >= 512) e -= 1024;
            n = (ulong)((Bits >> RationalBits) & Limit);
            d = (ulong)(Bits & Limit);
        }
        else
        {
            int field = (int)((Bits >> FractionBits) & BinaryExponentMask);
            e = Math.Max(1,field) - Bias - FractionBits;
            n = (Bits & (Hidden-1)) + (field == 0 ? 0 : Hidden);
            d = 1;
        }
    }

    /// <summary>Compares the exact numerical values, including equivalent encodings.</summary>
    public int CompareTo(DRNumber128 other)
    {
        if (Bits == other.Bits) return 0;
        Parts(out bool negativeX, out UInt128 an, out ulong ad, out int ae);
        other.Parts(out bool negativeY, out UInt128 bn, out ulong bd, out int be);
        int sx = an == 0 ? 0 : negativeX ? -1 : 1;
        int sy = bn == 0 ? 0 : negativeY ? -1 : 1;
        if (sx != sy) return sx < sy ? -1 : 1;
        if (sx == 0) return 0;
        int magnitude;
        if (FixedWidth.Length(an) + (64 - (int)ulong.LeadingZeroCount(bd)) <= 128 &&
            FixedWidth.Length(bn) + (64 - (int)ulong.LeadingZeroCount(ad)) <= 128)
            magnitude = FixedWidth.CompareScaled(an * bd, ae, bn * ad, be);
        else
        {
            // Wide binary significand against a rational field: cross products exceed 128 bits.
            var (leftN, leftD) = AsFraction();
            var (rightN, rightD) = other.AsFraction();
            magnitude = (BigInteger.Abs(leftN) * rightD).CompareTo(BigInteger.Abs(rightN) * leftD);
        }
        return sx < 0 ? -magnitude : magnitude;
    }

    /// <summary>Determines whether the other value is numerically equal, including equivalent encodings.</summary>
    public bool Equals(DRNumber128 other) => CompareTo(other) == 0;
    /// <summary>Determines whether the other value is numerically equal, including equivalent encodings.</summary>
    public override bool Equals(object? obj) => obj is DRNumber128 other && Equals(other);

    // Canonical form (odd coprime n and d, exponent e) is unique per value, so every encoding of a value hashes alike.
    /// <summary>Returns a hash of the numerical value shared by equivalent encodings.</summary>
    public override int GetHashCode()
    {
        Parts(out bool negative, out UInt128 n, out ulong d, out int e);
        if (n == 0) return 0;
        int tn = (int)UInt128.TrailingZeroCount(n), td = System.Numerics.BitOperations.TrailingZeroCount(d);
        n >>= tn;
        d >>= td;
        e += tn - td;
        if (d != 1)
        {
            // d != 1 only for rational mode, where n fits in 58 bits.
            ulong small = (ulong)n, g = FixedWidth.Gcd64(small, d);
            if (g != 1) { n = small / g; d /= g; }
        }
        return HashCode.Combine(negative, (ulong)(n >> 64), (ulong)n, d, e);
    }

    /// <summary>Tests numerical equality.</summary>
    public static bool operator ==(DRNumber128 left, DRNumber128 right) => left.Equals(right);
    /// <summary>Tests numerical inequality.</summary>
    public static bool operator !=(DRNumber128 left, DRNumber128 right) => !left.Equals(right);
    /// <summary>Tests whether the left operand is numerically smaller.</summary>
    public static bool operator <(DRNumber128 left, DRNumber128 right) => left.CompareTo(right) < 0;
    /// <summary>Tests whether the left operand is numerically larger.</summary>
    public static bool operator >(DRNumber128 left, DRNumber128 right) => left.CompareTo(right) > 0;
    /// <summary>Tests whether the left operand is numerically smaller or equal.</summary>
    public static bool operator <=(DRNumber128 left, DRNumber128 right) => left.CompareTo(right) <= 0;
    /// <summary>Tests whether the left operand is numerically larger or equal.</summary>
    public static bool operator >=(DRNumber128 left, DRNumber128 right) => left.CompareTo(right) >= 0;

    static DRNumber128 FromValidBits(UInt128 bits)
    {
        bool isZero = (bits & Mode) == 0 ? (bits & (Sign - 1)) == 0
            : ((bits >> RationalBits) & Limit) == 0;
        return isZero ? default : new(bits);
    }

    /// <summary>Converts the exact Bits source value using BestFraction.</summary>
    public static DRNumber128 FromBits(UInt128 bits) => TryDecodeBits(bits, out var value)
        ? value : throw new ArgumentException("Reserved encoding", nameof(bits));

    static bool TryDecodeBits(UInt128 bits, out DRNumber128 value)
    {
        value = default;
        if ((bits & Mode) != 0 ? (bits & Limit) == 0 : ((bits >> FractionBits) & BinaryExponentMask) == BinaryExponentMask)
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
    public static DRNumber128 FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != ByteSize)
            throw new ArgumentException("Unexpected DRNumber payload length.", nameof(bytes));
        return FromBits(BinaryPrimitives.ReadUInt128BigEndian(bytes));
    }

    /// <summary>Returns the exact value as a reduced signed numerator and positive denominator.</summary>
    public (BigInteger N, BigInteger D) AsFraction()
    {
        int e;
        BigInteger n, d;
        if (IsRational)
        {
            e = (int)((Bits >> (2 * RationalBits)) & RationalExponentMask);
            if (e >= 512) e -= 1024;
            n = (ulong)((Bits >> RationalBits) & Limit);
            d = (ulong)(Bits & Limit);
        }
        else
        {
            int field = (int)((Bits >> FractionBits) & BinaryExponentMask);
            e = Math.Max(1,field) - Bias - FractionBits;
            n = (BigInteger)((Bits & (Hidden-1)) + (field == 0 ? 0 : Hidden));
            d = 1;
        }
        n <<= Math.Max(e,0);
        d <<= Math.Max(-e,0);
        var gcd = BigInteger.GreatestCommonDivisor(n,d);
        return ((Bits & Sign) == 0 ? n/gcd : -n/gcd, d/gcd);
    }

    // Double approximation with relative error at most a few 2^-53 (overflow and underflow give infinity or 0).
    internal double Approx()
    {
        double value;
        if (IsRational)
        {
            int e = (int)((Bits >> (2 * RationalBits)) & RationalExponentMask);
            if (e >= 512) e -= 1024;
            value = (double)(ulong)((Bits >> RationalBits) & Limit) / (ulong)(Bits & Limit)
                * BitConverter.Int64BitsToDouble((long)(e + 1023) << 52);
        }
        else
        {
            Parts(out _, out UInt128 n, out _, out int e);
            value = n == 0 ? 0.0 : Math.ScaleB((double)n, e);
        }
        return (Bits & Sign) == 0 ? value : -value;
    }

    /// <summary>Converts to the closest binary64 value using nearest-even rounding.</summary>
    public double ToDouble()
    {
        if (!Baseline && IsRational) return RationalToDouble();
        var (n, d) = AsFraction();
        ulong sign = (Bits & Sign) == 0 ? 0 : 1UL << 63;
        if (n.IsZero) return BitConverter.UInt64BitsToDouble(sign);
        n = BigInteger.Abs(n);
        int exponent = Math.Max(-1022, Log2(n,d));
        if (exponent > 1023) return sign == 0 ? double.PositiveInfinity : double.NegativeInfinity;
        int shift = exponent - 52;
        BigInteger mantissa = RoundQuotient(n << Math.Max(0,-shift), d << Math.Max(0,shift), out _);
        const ulong hidden = 1UL << 52;
        if (mantissa == 2 * hidden) { mantissa >>= 1; exponent++; }
        ulong word = mantissa < hidden ? (ulong)mantissa
            : ((ulong)(exponent+1023) << 52) | ((ulong)mantissa-hidden);
        return BitConverter.UInt64BitsToDouble(sign | word);
    }

    // A nonzero rational word has a normal Double result. The shifted
    // numerator is less than denominator * 2^53, so it fits in UInt128.
    double RationalToDouble()
    {
        Parts(out bool negative, out UInt128 n, out ulong d, out int power);
        int log = FixedWidth.Length(n) - FixedWidth.Length(d);
        if (FixedWidth.CompareScaled(n,0,d,log)<0) log--;
        int shift = 52-log;
        UInt128 dividend = n << Math.Max(0,shift);
        UInt128 divisor = (UInt128)d << Math.Max(0,-shift);
        UInt128 mantissa = Wide128.DivRem(dividend,divisor,out var remainder);
        UInt128 complement = divisor - remainder;
        if (remainder > complement || (remainder == complement && (mantissa & 1) != 0)) mantissa++;

        // A carry out of the mantissa increments the exponent field.
        ulong word = ((ulong)(power+log+1022)<<52) + (ulong)mantissa;
        ResearchTrace.Mark("rational-to-double-fixed");
        return BitConverter.UInt64BitsToDouble(word | (negative ? 1UL<<63 : 0));
    }

    /// <summary>Converts the exact Double source value using BestFraction.</summary>
    public static DRNumber128 FromDouble(double x)
    {
        if (TryFromDoubleExact(x, out var result)) return result;
        throw new ArgumentOutOfRangeException(nameof(x));
    }

    static DRNumber128 PackNormalDyadic(UInt128 n, int top, int scale, UInt128 sign) =>
        new(sign | ((UInt128)(scale+top+Bias)<<FractionBits) | ((n<<(FractionBits-top))-Hidden));

    // The caller supplies positive 128-bit operands. Its power-of-two
    // denominator cannot take the result into the binary subnormal range.
    static bool TryDyadicRatio(UInt128 n, UInt128 d, UInt128 sign, out DRNumber128 result)
    {
        if ((d & (d-1)) == 0)
        {
            int top=(int)UInt128.Log2(n);
            int scale=-(int)UInt128.Log2(d);
            if (top>FractionBits)
            {
                int remove=(int)UInt128.TrailingZeroCount(n);
                n>>=remove;
                top-=remove;
                scale+=remove;
            }
            if (top<=FractionBits)
            {
                result=PackNormalDyadic(n,top,scale,sign);
                return true;
            }
        }
        result=default;
        return false;
    }

    static int Log2(BigInteger n, BigInteger d)
    {
        int e = checked((int)(n.GetBitLength()-d.GetBitLength()));
        return e - ((e >= 0 ? n < (d << e) : (n << -e) < d) ? 1 : 0);
    }

    static DRNumber128 Pack(UInt128 sign, int exponent, ulong n, ulong d) =>
        new(Mode | sign | ((UInt128)(exponent & RationalExponentMask) << (2 * RationalBits))
            | ((UInt128)n << RationalBits) | d);

    static BigInteger RoundQuotient(BigInteger numerator, BigInteger denominator, out BigInteger error)
    {
        var quotient = BigInteger.DivRem(numerator,denominator,out error);
        if (2*error > denominator || (2*error == denominator && !quotient.IsEven))
        {
            quotient++;
            error=denominator-error;
        }
        return quotient;
    }

    // With at most 128 bits per input, exact dyadics are always normal.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    static bool TryExact64(ulong n, ulong d, UInt128 sign, out DRNumber128 result, int scale=0)
    {
        int tn=BitOperations.TrailingZeroCount(n), td=BitOperations.TrailingZeroCount(d);
        n >>= tn;
        d >>= td;
        int power=scale+tn-td, top=BitOperations.Log2(n);
        if (d==1 && top<=111)
        {
            result=PackNormalDyadic(n,top,power,sign);
            return true;
        }
        int roomN=57-top, roomD=57-BitOperations.Log2(d);
        int exponent=Math.Max(-512,power-roomN);
        if (roomN>=0 && roomD>=0 && exponent<=Math.Min(511,power+roomD))
        {
            result=Pack(sign,exponent,n<<Math.Max(0,power-exponent),d<<Math.Max(0,exponent-power));
            return true;
        }
        result=default;
        return false;
    }

    internal static bool TryEncodeAccumulated(bool negative, UInt128 n, UInt128 d, int scale,
        Rounding rounding, out DRNumber128 result)
    {
        FixedWidth.Reduce(ref n,ref d);
        var sign = negative ? Sign : 0;
        // Exact packing with a separate scale assumes a normal binary result.
        if (scale >= -16256 && scale <= 16256 &&
            TryExact128(n,d,sign,out result,scale))
            return true;
        result = default;
        if (FixedWidth.Length(n) + Math.Max(0,scale) > 128 ||
            FixedWidth.Length(d) + Math.Max(0,-scale) > 128)
            return false;
        result = EncodeReduced(n << Math.Max(0,scale),d << Math.Max(0,-scale),sign,rounding==Rounding.Binary);
        return true;
    }

    static bool TryExact128(UInt128 n, UInt128 d, UInt128 sign, out DRNumber128 result, int scale=0)
    {
        if ((n | d)<=ulong.MaxValue)
            return TryExact64((ulong)n,(ulong)d,sign,out result,scale);
        int tn=(int)UInt128.TrailingZeroCount(n), td=(int)UInt128.TrailingZeroCount(d);
        n >>= tn;
        d >>= td;
        int power=scale+tn-td, top=(int)UInt128.Log2(n);
        if (d==1 && top<=FractionBits)
        {
            result=PackNormalDyadic(n,top,power,sign);
            return true;
        }
        int roomN=RationalBits-1-top, roomD=RationalBits-1-(int)UInt128.Log2(d);
        int exponent=Math.Max(-512,power-roomN);
        if (roomN>=0 && roomD>=0 && exponent<=Math.Min(511,power+roomD))
        {
            result=Pack(sign,exponent,(ulong)n << Math.Max(0,power-exponent),
                         (ulong)d << Math.Max(0,exponent-power));
            return true;
        }
        result=default;
        return false;
    }

    /// <summary>Converts the exact numerator and nonzero denominator using BestFraction.</summary>
    public static DRNumber128 FromFraction(long n, long d) => EncodeInt64(n,d,false);

    /// <summary>Converts the exact numerator and nonzero denominator using the specified rounding policy.</summary>
    public static DRNumber128 FromFraction(long n, long d, Rounding rounding) =>
        EncodeInt64(n,d,rounding == Rounding.Binary);

    static DRNumber128 EncodeInt64(long n, long d, bool fast)
    {
        if (d==0) throw new DivideByZeroException();
        if (n==0) return default;
        if (Baseline) return EncodeFraction(n,d,false,fast);
        UInt128 sign = (n<0)==(d<0) ? 0 : Sign;
        ulong numerator=FixedWidth.Magnitude(n), denominator=FixedWidth.Magnitude(d);
        if (BitOperations.IsPow2(denominator))
            return PackNormalDyadic(numerator,BitOperations.Log2(numerator),-BitOperations.Log2(denominator),sign);
        FixedWidth.Cancel(ref numerator,ref denominator);
        // The unscaled reduced fields already fit the rational layout.
        // The exact packer still selects a binary word for dyadic results.
        if ((numerator | denominator) <= Limit &&
            TryExact64(numerator, denominator, sign, out var exact))
            return exact;
        return EncodeReduced((UInt128)numerator,denominator,sign,fast);
    }

    /// <summary>Succeeds only when n/d is stored without rounding.</summary>
    public static bool TryFromFractionExact(long n, long d, out DRNumber128 result)
    {
        if (d==0) throw new DivideByZeroException();
        result=default;
        if (n==0) return true;
        if (Baseline) return TryFromFractionExact((BigInteger)n,d,out result);
        UInt128 sign = (n<0)==(d<0) ? 0 : Sign;
        ulong numerator=FixedWidth.Magnitude(n), denominator=FixedWidth.Magnitude(d);
        if (BitOperations.IsPow2(denominator))
        {
            result=PackNormalDyadic(numerator,BitOperations.Log2(numerator),-BitOperations.Log2(denominator),sign);
            return true;
        }
        FixedWidth.Cancel(ref numerator,ref denominator);
        return TryExact64(numerator,denominator,sign,out result);
    }

    /// <summary>Converts the exact numerator and nonzero denominator using BestFraction.</summary>
    public static DRNumber128 FromFraction(BigInteger n, BigInteger d) => EncodeFraction(n,d,false);

    /// <summary>Converts the exact numerator and nonzero denominator using the specified rounding policy.</summary>
    public static DRNumber128 FromFraction(BigInteger n, BigInteger d, Rounding rounding) =>
        EncodeFraction(n,d,false,rounding == Rounding.Binary);

    /// <summary>Succeeds only when n/d is stored without rounding.</summary>
    public static bool TryFromFractionExact(BigInteger n, BigInteger d, out DRNumber128 result)
    {
        if (d.IsZero) throw new DivideByZeroException();
        result = default;
        if (n.IsZero) return true;
        UInt128 sign = n.Sign == d.Sign ? 0 : Sign;
        n = BigInteger.Abs(n);
        d = BigInteger.Abs(d);
        if (!Baseline && n.GetBitLength()<=128 && d.GetBitLength()<=128)
        {
            UInt128 numerator=(UInt128)n, denominator=(UInt128)d;
            if (TryDyadicRatio(numerator,denominator,sign,out result)) return true;
            FixedWidth.Reduce(ref numerator,ref denominator);
            return TryExact128(numerator,denominator,sign,out result);
        }
        var gcd = BigInteger.GreatestCommonDivisor(n,d);
        if (!gcd.IsOne) { n /= gcd; d /= gcd; }
        if (n.GetBitLength() <= 128 && d.GetBitLength() <= 128)
            return TryExact128((UInt128)n,(UInt128)d,sign,out result);
        // Both policies return every exact representation before searching
        // for approximations. Only equality can succeed here.
        DRNumber128 rounded;
        try { rounded = EncodeReduced(n,d,sign,!Baseline); }
        catch (OverflowException) { return false; }
        var (rn,rd) = rounded.AsFraction();
        if (rd != d || BigInteger.Abs(rn) != n) return false;
        result = rounded;
        return true;
    }

    static DRNumber128 EncodeFraction(BigInteger n, BigInteger d, bool reduced, bool fast = false)
    {
        if (d.IsZero) { ResearchTrace.Mark("divide-by-zero"); throw new DivideByZeroException(); }
        if (n.IsZero) { ResearchTrace.Mark("zero-ingress"); return default; }
        UInt128 sign = n.Sign == d.Sign ? 0 : Sign;
        n=BigInteger.Abs(n);
        d=BigInteger.Abs(d);
        if ( n.GetBitLength()<=128 && d.GetBitLength()<=128)
        {
            UInt128 pn=(UInt128)n, pd=(UInt128)d;
            if (!Baseline && TryDyadicRatio(pn,pd,sign,out var exact)) { ResearchTrace.Mark("fixed-dyadic"); return exact; }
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
    static DRNumber128 EncodeReduced(UInt128 n, UInt128 d, UInt128 sign, bool fast)
    {
        if (TryExact128(n,d,sign,out var exact)) { ResearchTrace.Mark("fixed-exact"); return exact; }
        if (!Baseline && (n|d)<=ulong.MaxValue)
        {
            ResearchTrace.Mark("fixed-64-ratio");
            return Encode64Ratio((ulong)n,(ulong)d,sign,fast);
        }
        if (!Baseline && TryEncodeWide(n,d,sign,fast,out var wide)) { ResearchTrace.Mark("fixed-wide"); return wide; }
        return EncodeReduced((BigInteger)n,(BigInteger)d,sign,fast);
    }

    // Reduced n/d with operands up to 128 bits, for binades -70 through 111: a 256-by-128-bit division gives the
    // binary candidate and the two-exponent search compares 256-bit distances. False sends the caller to BigInteger.
    static bool TryEncodeWide(UInt128 n, UInt128 d, UInt128 sign, bool fast, out DRNumber128 result)
    {
        result=default;
        int log=FixedWidth.Length(n)-FixedWidth.Length(d);
        if (log>=0 ? n<(d<<log) : (n<<-log)<d) log--;
        if (log<RationalBits-128 || log>FractionBits) return false;
        int up=FractionBits-log;
        UInt128 high = up == 0 ? 0 : up < 128 ? n >> (128-up) : n << (up-128);
        UInt128 low = up < 128 ? n << up : 0;
        UInt128 mantissa=Wide128.DivRem256(high,low,d,out var remainder);
        UInt128 error=remainder, complement=d-remainder;
        if (remainder>complement || (remainder==complement && (mantissa&1)!=0))
        {
            mantissa++;
            error=complement;
        }
        int exponent=log;
        if (mantissa==2*Hidden) { mantissa>>=1; exponent++; }
        var binary=new DRNumber128(sign | ((UInt128)(exponent+Bias)<<FractionBits) | (mantissa-Hidden));
        if (fast || error==0) { result=binary; return true; }
        ResearchTrace.Mark("fixed-wide-window-attempt");
        var best=WideSearch.TryBestTwoExponentsShifted(n,d,log,error,up,Limit,RationalBits,-512,511);
        if (!best.Fits) return false;
        ResearchTrace.Mark("fixed-wide-window-selected");
        result=best.N==0 ? binary : Pack(sign,best.Exponent,best.N,best.D);
        return true;
    }

    // A quotient of two UInt64s lies within the two-exponent search window.
    // Divide binary digits in blocks, carrying the exact remainder for one rounding.
    static DRNumber128 Encode64Ratio(ulong n, ulong d, UInt128 sign, bool fast)
    {
        int top=BitOperations.Log2(n)-BitOperations.Log2(d);
        if (top>=0 ? n<(UInt128)d<<top : (UInt128)n<<-top<d) top--;
        int up=FractionBits-top;
        UInt128 mantissa=n/d, remainder=n%d;
        for(int digits=up;digits>0;)
        {
            int step=Math.Min(64,digits);
            var (part,rest)=UInt128.DivRem(remainder<<step,d);
            mantissa=(mantissa<<step)|part;
            remainder=rest;
            digits-=step;
        }
        UInt128 binaryError=remainder;
        if (2*remainder>d || (2*remainder==d && (mantissa&1)!=0))
        {
            mantissa++;
            binaryError=d-remainder;
        }
        int binaryTop=top;
        if (mantissa==2*Hidden) { mantissa>>=1; binaryTop++; }
        var binary=new DRNumber128(sign | ((UInt128)(binaryTop+Bias)<<FractionBits) | (mantissa-Hidden));
        if (fast || binaryError==0) return binary;

        UInt128 bestError=0,bestDen=1;
        ulong bestP=0,bestQ=1,bestOddP=0,bestOddQ=0;
        int bestExp=0,bestLowest=0,bestScale=0;
        ResearchTrace.Mark("fixed-64-ratio-window");
        for(int e=top;e<=top+1;e++)
        {
            int down=Math.Max(0,-e);
            UInt128 targetN=(UInt128)n<<down, targetD=(UInt128)d<<Math.Max(0,e);
            var neighbors=FixedWidth.BoundedNeighbors(targetN,targetD,Limit);
            Consider(neighbors.P,neighbors.Q);
            Consider(neighbors.OtherP,neighbors.OtherQ);

            void Consider(ulong p,ulong q)
            {
                if (p==0 || q==0) return;
                // Binade normalization needs at most 65-bit operands. Their
                // products with the 58-bit fields therefore fit in UInt128.
                UInt128 left=targetN*q,right=targetD*p;
                UInt128 diff=left>=right?left-right:right-left;
                UInt128 den=(UInt128)q<<down;
                int compare=bestP==0
                    ? (diff==0?-1:FixedWidth.CompareScaled(diff,up-down,binaryError*q,0))
                    : WideSearch.CompareProducts(diff,bestDen,bestError,den);
                if (compare>0 || (compare==0 && bestP==0)) return;
                int tp=BitOperations.TrailingZeroCount(p),tq=BitOperations.TrailingZeroCount(q);
                ulong oddP=p>>tp,oddQ=q>>tq;
                int scale=e+tp-tq;
                int lowest=Math.Max(-512,scale-(RationalBits-1-BitOperations.Log2(oddP)));
                if (compare==0)
                {
                    if (lowest>bestLowest) return;
                    if (lowest==bestLowest)
                    {
                        int origin=Math.Min(e,bestExp);
                        if (((UInt128)p*bestQ<<(e-origin))>=((UInt128)bestP*q<<(bestExp-origin))) return;
                    }
                }
                bestP=p; bestQ=q; bestOddP=oddP; bestOddQ=oddQ;
                bestExp=e; bestLowest=lowest; bestScale=scale;
                bestError=diff; bestDen=den;
            }
        }
        if (bestP==0) return binary;
        int shift=bestScale-bestLowest;
        return Pack(sign,bestLowest,bestOddP<<Math.Max(0,shift),bestOddQ<<Math.Max(0,-shift));
    }

    static readonly bool Baseline = AppContext.TryGetSwitch("DRNumber.BigIntegerOnly", out bool enabled) && enabled;

    // Best fraction by two bounded-fraction searches instead of one per exponent. Let v = n/d and i = floor(log2 v).
    // Any p/q*2^j (p,q <= Limit) next to v can be rewritten as p'/q'*2^i or p'/q'*2^(i+1) with p',q' <= Limit.
    // The encoding is the one the exponent scan finds first: the lowest exponent at which the coprime fields fit.
    // error/unitD is the binary candidate's error; ties prefer it. False when v is near the ends of the exponent range.
    static bool TryBestTwoExponents(BigInteger n, BigInteger d, int i0, UInt128 sign,
        BigInteger error, BigInteger unitD, UInt128 binary, out DRNumber128 result)
    {
        result=default;
        if (i0<-512 || i0>510) return false;
        BigInteger bestDiff=error, bestDen=unitD;
        ulong bestP=0, bestQ=1, bestPo=0, bestQo=0;
        int bestExp=0, bestJ=0, bestE=0;
        for (int exp=i0; exp<=i0+1; exp++)
        {
            int down=Math.Max(0,-exp);
            BigInteger targetN=n<<down, targetD=d<<Math.Max(0,exp);
            var pair=FixedWidth.BoundedNeighbors(targetN,targetD,Limit);
            Consider(pair.P,pair.Q);
            Consider(pair.OtherP,pair.OtherQ);

            void Consider(ulong p, ulong q)
            {
                if (p==0 || q==0) return;
                var diff=BigInteger.Abs(targetN*q-targetD*p);
                var den=(BigInteger)q<<down;
                int comparison=(diff*bestDen).CompareTo(bestDiff*den);
                if (comparison>0 || (comparison==0 && bestP==0)) return;
                int tp=BitOperations.TrailingZeroCount(p), tq=BitOperations.TrailingZeroCount(q);
                ulong po=p>>tp, qo=q>>tq;
                int canonical=exp+tp-tq;
                int lowest=Math.Max(-512,canonical-(RationalBits-(64-BitOperations.LeadingZeroCount(po))));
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

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static DRNumber128 EncodeReduced(BigInteger n, BigInteger d, UInt128 sign, bool fast)
    {
        ResearchTrace.Mark(Baseline ? "big-integer-only" : "big-integer-fallback");
        int log = Log2(n,d);
        int e = Math.Max(log,1-Bias);
        int shift = e-FractionBits;
        int up=Math.Max(0,-shift);
        BigInteger unitD=BigInteger.One << up;
        var scaledN=n << up;
        var scaledD = d << Math.Max(0,shift);
        var m = RoundQuotient(scaledN,scaledD,out var error);
        if (m == 2*BigHidden) { m >>= 1; e++; }
        if (e > Bias) { ResearchTrace.Mark("overflow"); throw new OverflowException(); }
        UInt128 bits = sign | (m < BigHidden ? (UInt128)m
            : ((UInt128)(e+Bias)<<FractionBits) | ((UInt128)m-Hidden));
        if (error.IsZero) { ResearchTrace.Mark("binary-exact"); return FromValidBits(bits); }

        int first = -512, last = Math.Min(511,Log2(scaledN+error,d << up)+RationalBits);
        var low=scaledN-error;
        if (low > 0) first = Math.Max(first,Log2(low,d << up)-RationalBits+1);
        if (first > last) { ResearchTrace.Mark("binary-only"); return FromValidBits(bits); }

        int tn = (int)BigInteger.TrailingZeroCount(n), td = (int)BigInteger.TrailingZeroCount(d);
        var oddN = n >> tn;
        var oddD = d >> td;
        int roomN = RationalBits-(int)oddN.GetBitLength(), roomD = RationalBits-(int)oddD.GetBitLength();
        int power = tn-td;
        int exact = Math.Max(first,power-roomN);
        if (roomN >= 0 && roomD >= 0 && exact <= Math.Min(last,power+roomD))
            return Pack(sign,exact,(ulong)oddN << Math.Max(0,power-exact),(ulong)oddD << Math.Max(0,exact-power));
        if (fast) return FromValidBits(bits);

        if (!Baseline && CertifiedWindow.TryNearest(n, d, log, 58, -512, error, unitD, out var selected))
        {
            ResearchTrace.Mark("certified-window");
            return selected.N == 0 ? FromValidBits(bits) : Pack(sign, selected.E, selected.N, selected.D);
        }

        if (!Baseline && TryBestTwoExponents(n,d,log,sign,error,unitD,bits,out var best))
        {
            ResearchTrace.Mark("big-integer-window");
            return best;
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
    public DRNumber128 Sqrt()
    {
        var (n,d) = AsFraction();
        var a = IntegerRoot(n);
        var b = IntegerRoot(d);
        if (a*a == n && b*b == d) return FromFraction(a,b);
        int exponent = Log2(n,d) >> 1;
        for (int precision=160; ; precision*=2)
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
            exponent = (int)((Bits >> (2 * RationalBits)) & RationalExponentMask);
            if (exponent >= 512) exponent -= 1024;
            n = (ulong)((Bits >> RationalBits) & Limit);
            d = (ulong)(Bits & Limit);
        }
        else
        {
            int field = (int)((Bits >> FractionBits) & BinaryExponentMask);
            UInt128 significand = (Bits & (Hidden - 1)) + (field == 0 ? 0 : Hidden);
            if (significand == 0) { n = 0; d = 1; return true; }
            int trailing = (int)UInt128.TrailingZeroCount(significand);
            significand >>= trailing;
            if (significand > ulong.MaxValue) { n = 0; d = 1; return false; }
            n = (ulong)significand;
            d = 1;
            exponent = Math.Max(1, field) - Bias - FractionBits + trailing;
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
    static bool TrySmallFraction(DRNumber128 x, DRNumber128 y, Operation op, out UInt128 n, out UInt128 den, out UInt128 sign)
    {
        n=0; den=1; sign=0;
        if (!x.TrySmallRatio(out var a,out var b) || !y.TrySmallRatio(out var c,out var d))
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

    static bool TrySmall(DRNumber128 x, DRNumber128 y, Operation op, bool fast, out DRNumber128 result)
    {
        result=default;
        if (!TrySmallFraction(x,y,op,out var n,out var den,out var sign)) return false;
        ResearchTrace.Mark("arithmetic-small-ratio");
        if (n==0) return true;
        if (n==den)
        {
            result=new(sign | ((UInt128)16383 << 111));
            return true;
        }
        FixedWidth.Reduce(ref n,ref den);
        result=EncodeReduced(n,den,sign,fast);
        return true;
    }

    static bool TryBinary(DRNumber128 x, DRNumber128 y, bool multiply, out DRNumber128 result)
    {
        result=default;
        const int fraction=111, bias=16383;
        int ex=(int)((x.Bits & (Sign-1))>>fraction);
        int ey=(int)((y.Bits & (Sign-1))>>fraction);
        UInt128 nx=(x.Bits & (Hidden-1))+(ex==0 ? 0 : Hidden);
        UInt128 ny=(y.Bits & (Hidden-1))+(ey==0 ? 0 : Hidden);
        if (!multiply && nx==0) { result=y; return true; }
        if (!multiply && ny==0) { result=x; return true; }
        var sign=(x.Bits^y.Bits)&Sign;
        bool subtract=sign!=0;
        if (!FixedWidth.TryBinary(nx,Math.Max(1,ex)-bias-fraction,
            ny,Math.Max(1,ey)-bias-fraction,subtract,multiply,bias,fraction,570,out var word,out var flipped))
            return false;
        if (word!=0)
        {
            if (!multiply) sign=(flipped ? y.Bits : x.Bits)&Sign;
            result=new((UInt128)word|sign);
        }
        return true;
    }

    /// <summary>Adds the operands using BestFraction.</summary>
    public static DRNumber128 operator +(DRNumber128 x, DRNumber128 y) => Add(x,y,false);
    /// <summary>Subtracts the right operand using BestFraction.</summary>
    public static DRNumber128 operator -(DRNumber128 x, DRNumber128 y) => Add(x,FromValidBits(y.Bits ^ Sign),false);
    /// <summary>Multiplies the operands using BestFraction.</summary>
    public static DRNumber128 operator *(DRNumber128 x, DRNumber128 y) => Multiply(x,y,false);
    /// <summary>Divides the operands using BestFraction.</summary>
    public static DRNumber128 operator /(DRNumber128 x, DRNumber128 y) => Divide(x,y,false);

    /// <summary>Arithmetic with an explicit rounding policy. Exact results are identical in every policy.</summary>
    public static DRNumber128 Add(DRNumber128 x, DRNumber128 y, Rounding rounding) => Add(x,y,rounding == Rounding.Binary);
    /// <summary>Returns the difference using the selected rounding policy.</summary>
    public static DRNumber128 Subtract(DRNumber128 x, DRNumber128 y, Rounding rounding) =>
        Add(x,FromValidBits(y.Bits ^ Sign),rounding == Rounding.Binary);
    /// <summary>Returns the product using the selected rounding policy.</summary>
    public static DRNumber128 Multiply(DRNumber128 x, DRNumber128 y, Rounding rounding) => Multiply(x,y,rounding == Rounding.Binary);
    /// <summary>Returns the quotient using the selected rounding policy.</summary>
    public static DRNumber128 Divide(DRNumber128 x, DRNumber128 y, Rounding rounding) => Divide(x,y,rounding == Rounding.Binary);

    static int RationalScale(UInt128 bits) => ((int)((bits >> (2 * RationalBits)) & RationalExponentMask) ^ 512) - 512;

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    static bool HasSharedDenominator(DRNumber128 x, DRNumber128 y) =>
        (x.Bits & y.Bits & Mode) != 0 &&
        ((x.Bits ^ y.Bits) & Limit) == 0 && !Baseline;

    static bool TryAddSharedDenominator(DRNumber128 x, DRNumber128 y, out DRNumber128 result, bool roundBinary = false, bool roundScaled = false)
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

        // Each shifted field uses at most 58 + 4 bits. The sum has one more bit.
        ulong a = (ulong)((x.Bits >> RationalBits) & Limit) << Math.Max(0, shift);
        ulong b = (ulong)((y.Bits >> RationalBits) & Limit) << Math.Max(0, -shift);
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
        bool exact = TryExact64(numerator, denominator, sign, out result, scale);
        ResearchTrace.Mark(exact ? "rational-add-shared-exact" : "rational-add-shared-inexact");
        // Beyond 64 scale bits the general path can expand compact raw
        // fields into large integers just to round the same scaled ratio.
        if (!exact && roundScaled && (scale < -64 || scale > 64))
            return TryRoundScaledSum(numerator, denominator, scale, sign, roundBinary, out result);
        if (exact || !roundBinary || scale != 0)
            return exact;

        // The reduced fields already form the unscaled fraction used by the
        // fixed-width encoder.
        result = EncodeReduced(numerator, denominator, sign, true);
        ResearchTrace.Mark("rational-add-shared-binary");
        return true;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static bool TryRoundScaledSum(ulong numerator, ulong denominator, int scale, UInt128 sign,
        bool binary, out DRNumber128 result)
    {
        // The aligned numerator has at most 63 bits. With the legal
        // rational scales, the binary candidate is normal and fits.
        int top = scale + BinaryQuotient.FloorLog(numerator, denominator);
        UInt128 word = BinaryQuotient.Round(numerator, denominator, scale, top, Bias, FractionBits, out var error);
        if (!binary && error != 0 && !FixedWidth.OutsideRationalEnvelope(top, 570))
        {
            var best = WideSearch.TryBestScaledQuotient(numerator, denominator, scale, top, error,
                FractionBits, Limit, RationalBits, -512, 511);
            if (!best.Fits)
            {
                result = default;
                return false;
            }
            if (best.N != 0)
            {
                result = Pack(sign, best.Exponent, best.N, best.D);
                ResearchTrace.Mark("rational-add-scaled-rounded");
                return true;
            }
        }
        result = FromValidBits(word | sign);
        ResearchTrace.Mark("rational-add-scaled-rounded");
        return true;
    }

    // A conservative cell bound for a normal dominant operand. If L is a
    // lower bound on its binade, any nearby rational candidate has scale
    // >= L-58. Distinct rationals are then separated by more than
    // 2^(L-174), using the product of two at-most-58-bit denominators.
    // Nearby binary points and half-ulp boundaries use a quantum of at
    // least 2^(L-113). A rational input is either exactly binary (its
    // dyadic significand has <=58 bits) or is separated from those
    // boundaries by more than 2^(L-171).
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static bool TryAddSeparated(DRNumber128 dominant, DRNumber128 minor, bool binary, out DRNumber128 result)
    {
        result = default;
        dominant.Parts(out _, out var a, out ulong b, out int e);
        minor.Parts(out _, out var c, out ulong d, out int f);
        if (a == 0 || c == 0) return false;

        int lower = e + FixedWidth.Length(a) - FixedWidth.Length(b) - 1;
        int upper = f + FixedWidth.Length(c) - FixedWidth.Length(d) + 1;
        if (upper > lower - 176) return false;

        if (!dominant.IsRational)
        {
            // Require a normal binade and a normal predecessor. This
            // also keeps the binary spacing proof valid on cancellation.
            if (((dominant.Bits >> FractionBits) & BinaryExponentMask) < 2) return false;
            result = dominant;
        }
        else
        {
            ulong numerator = (ulong)a;
            FixedWidth.Cancel(ref numerator, ref b);
            UInt128 sign = dominant.Bits & Sign;
            if (binary)
            {
                // A nonzero perturbation is separated from every exact
                // representable point, including this rational operand.
                int top = e + BinaryQuotient.FloorLog(numerator, b);
                UInt128 bits = BinaryQuotient.Round(numerator, b, e, top, Bias, FractionBits, out _);
                result = FromValidBits(bits | sign);
            }
            else if (!TryExact64(numerator, b, sign, out result, e)) return false;
        }
        ResearchTrace.Mark("add-certified-separated");
        return true;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    static int AddScaleAnchor(DRNumber128 value) => value.IsRational ? RationalScale(value.Bits) :
        (int)((value.Bits >> FractionBits) & BinaryExponentMask) - Bias;

    static DRNumber128 Add(DRNumber128 x, DRNumber128 y, bool fast)
    {
        if (x.IsRational)
        {
            if (y.IsRational && ((ulong)(x.Bits ^ y.Bits) & Limit) == 0 && !Baseline &&
                TryAddSharedDenominator(x, y, out var shared, fast, roundScaled: true))
                return shared;
        }
        else if (!y.IsRational && TryBinary(x, y, false, out var binary))
            return binary;
        if (!Baseline && (x.IsRational || y.IsRational))
        {
            int difference = AddScaleAnchor(x) - AddScaleAnchor(y);
            if (difference > 120 && TryAddSeparated(x, y, fast, out var separated)) return separated;
            if (difference < -120 && TryAddSeparated(y, x, fast, out separated)) return separated;
        }
        if (TrySmall(x,y,Operation.Add,fast,out var exact)) return exact;
        ResearchTrace.Mark("arithmetic-big-integer");
        var (a,b)=x.AsFraction(); var (c,d)=y.AsFraction();
        return b==d ? EncodeFraction(a+c,b,false,fast) : EncodeFraction(a*d+c*b,b*d,false,fast);
    }

    static bool TryRationalProduct(DRNumber128 x, DRNumber128 y, bool divide, out DRNumber128 value)
    {
        value=default;
        if (Baseline || (x.Bits & y.Bits & Mode)==0) return false;
        ulong a = (ulong)((x.Bits >> RationalBits) & Limit), b = (ulong)(x.Bits & Limit);
        ulong c = (ulong)((y.Bits >> RationalBits) & Limit), d = (ulong)(y.Bits & Limit);
        int ex = RationalScale(x.Bits), ey = RationalScale(y.Bits);
        int scale = divide ? ex - ey : ex + ey;
        FixedWidth.MultiplyFields(a, b, divide ? d : c, divide ? c : d,
            ref scale, out var numerator, out var denominator);
        bool exact = TryExact128(numerator, denominator, (x.Bits ^ y.Bits) & Sign, out value, scale);
        ResearchTrace.Mark(exact ? "rational-product-exact" : "rational-product-inexact");
        return exact;
    }

    // Two normal binary significands each have 112 bits. Outside the
    // rational envelope the adjacent binary candidates decide either policy.
    static bool TryWideBinaryProduct(DRNumber128 x, DRNumber128 y, out DRNumber128 result)
    {
        result = default;
        if (Baseline || ((x.Bits | y.Bits) & Mode) != 0) return false;

        int ex = (int)((x.Bits >> FractionBits) & BinaryExponentMask);
        int ey = (int)((y.Bits >> FractionBits) & BinaryExponentMask);
        if (ex == 0 || ey == 0) return false;

        int top = ex + ey - 2*Bias;
        if (top is > -572 and < 570 || top < -Bias || top > Bias) return false;

        UInt128 a = Hidden | (x.Bits & (Hidden-1));
        UInt128 b = Hidden | (y.Bits & (Hidden-1));
        var (high, low) = WideSearch.FullProduct(a,b);
        int drop = 128 + FixedWidth.Length(high) - 1 - FractionBits;
        top += drop - FractionBits;
        UInt128 mantissa = (high << (128-drop)) | (low >> drop);
        UInt128 half = UInt128.One << (drop-1);
        UInt128 remainder = low & (half | (half-1));
        bool roundUp = remainder > half || (remainder == half && (mantissa & 1) != 0);
        // Keep subnormal, overflow and binades close to the rational hull on the existing path.
        if (top < 1-Bias || top > Bias || !FixedWidth.OutsideRationalEnvelope(top,570)) return false;
        if (roundUp && ++mantissa == 2*Hidden)
        {
            mantissa >>= 1;
            if (++top > Bias) return false;
        }
        ResearchTrace.Mark("wide-binary-multiply");
        result = new(((x.Bits^y.Bits)&Sign) | ((UInt128)(top+Bias)<<FractionBits) | (mantissa-Hidden));
        return true;
    }

    static DRNumber128 Multiply(DRNumber128 x, DRNumber128 y, bool fast)
    {
        if (!x.IsRational && !y.IsRational && TryBinary(x, y, true, out var binary)) return binary;
        if (TryRationalProduct(x,y,false,out var rational)) return rational;
        if (TryMixedPowerOfTwo(x, y, false, out var mixed)) return mixed;
        if (TrySmall(x,y,Operation.Multiply,fast,out var exact)) return exact;
        if (TryWideBinaryProduct(x,y,out var wide)) return wide;
        ResearchTrace.Mark("arithmetic-big-integer");
        var (a,b)=x.AsFraction(); var (c,d)=y.AsFraction();
        var (n,den)=FixedWidth.MultiplyReduced(a,b,c,d);
        return EncodeFraction(n,den,true,fast);
    }

    static bool TryMixedPowerOfTwo(DRNumber128 x, DRNumber128 y, bool divide, out DRNumber128 result)
    {
        result = default;
        if (((x.Bits ^ y.Bits) & Mode) == 0 || Baseline)
            return false;

        ResearchTrace.Mark("mixed-power-attempt");
        bool binaryFirst = (x.Bits & Mode) == 0;
        UInt128 binary = binaryFirst ? x.Bits : y.Bits;
        int field = (int)((binary >> FractionBits) & BinaryExponentMask);
        if (field == 0 || (binary & (Hidden - 1)) != 0)
            return false;

        UInt128 rational = binaryFirst ? y.Bits : x.Bits;
        ulong numerator = (ulong)((rational >> RationalBits) & Limit);
        ulong denominator = (ulong)(rational & Limit);
        int binaryScale = field - Bias;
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
        const int maxScale = Bias - RationalBits - 1;
        if (scale < -maxScale || scale > maxScale)
            return false;

        FixedWidth.Cancel(ref numerator, ref denominator);
        bool exact = TryExact64(numerator, denominator, (x.Bits ^ y.Bits) & Sign, out result, scale);
        ResearchTrace.Mark(exact ? "mixed-power-exact" : "mixed-power-inexact");
        return exact;
    }

    static bool TryDivideBinary(DRNumber128 x, DRNumber128 y, bool fast, out DRNumber128 result)
    {
        result = default;
        if (Baseline || x.Bits == 0 || y.Bits == 0)
            return false;

        int ex = (int)((x.Bits >> FractionBits) & BinaryExponentMask);
        int ey = (int)((y.Bits >> FractionBits) & BinaryExponentMask);
        UInt128 numerator = (x.Bits & (Hidden - 1)) | (ex == 0 ? 0 : Hidden);
        UInt128 denominator = (y.Bits & (Hidden - 1)) | (ey == 0 ? 0 : Hidden);
        int scale = Math.Max(1, ex) - Math.Max(1, ey);
        int log = (ex != 0 && ey != 0) ? (numerator < denominator ? -1 : 0)
            : BinaryQuotient.FloorLog(numerator, denominator);
        int top = scale + log;
        UInt128 sign = (x.Bits ^ y.Bits) & Sign;
        bool outside = FixedWidth.OutsideRationalEnvelope(top, 570);
        if (!outside)
        {
            BinaryQuotient.Normalize(ref numerator, ref denominator, ref scale);
            if (fast || (numerator | denominator) <= Limit || denominator == 1)
            {
                // Exact packing assumes normal binary results. The entire
                // rational envelope is normal for both physical formats.
                if (numerator != 1 && denominator != 1)
                    FixedWidth.Reduce(ref numerator, ref denominator);
                if (((numerator | denominator) <= Limit || denominator == 1) &&
                    TryExact128(numerator, denominator, sign, out result, scale))
                {
                    ResearchTrace.Mark("division-exact");
                    return true;
                }
                ResearchTrace.Mark("division-exact-rejected");
            }
        }

        if (outside) ResearchTrace.Mark("division-envelope");
        var word = BinaryQuotient.Round(numerator, denominator, scale, top, Bias, FractionBits, out var error);
        if (!fast && !outside && error != 0)
        {
            var best = WideSearch.TryBestScaledQuotient(numerator, denominator, scale, top,
                error, FractionBits, Limit, 58, -512, 511);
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

    static DRNumber128 Divide(DRNumber128 x, DRNumber128 y, bool fast)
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

    // Exact-or-fail arithmetic: false (and default) when the result would have to be rounded.
    /// <summary>Attempts to represent the exact sum without rounding.</summary>
    public static bool TryAddExact(DRNumber128 x, DRNumber128 y, out DRNumber128 result) =>
        TryExact(x,y,Operation.Add,out result);
    /// <summary>Attempts to represent the exact difference without rounding.</summary>
    public static bool TrySubtractExact(DRNumber128 x, DRNumber128 y, out DRNumber128 result) =>
        TryExact(x,FromValidBits(y.Bits ^ Sign),Operation.Add,out result);
    /// <summary>Attempts to represent the exact product without rounding.</summary>
    public static bool TryMultiplyExact(DRNumber128 x, DRNumber128 y, out DRNumber128 result) =>
        TryExact(x,y,Operation.Multiply,out result);
    /// <summary>Attempts to represent the exact quotient without rounding.</summary>
    public static bool TryDivideExact(DRNumber128 x, DRNumber128 y, out DRNumber128 result) =>
        TryExact(x,y,Operation.Divide,out result);

    /// <summary>Returns the exact sum or throws when it cannot be represented.</summary>
    public static DRNumber128 AddExact(DRNumber128 x, DRNumber128 y) =>
        TryAddExact(x,y,out var r) ? r : throw new InexactResultException();
    /// <summary>Returns the exact difference or throws when it cannot be represented.</summary>
    public static DRNumber128 SubtractExact(DRNumber128 x, DRNumber128 y) =>
        TrySubtractExact(x,y,out var r) ? r : throw new InexactResultException();
    /// <summary>Returns the exact product or throws when it cannot be represented.</summary>
    public static DRNumber128 MultiplyExact(DRNumber128 x, DRNumber128 y) =>
        TryMultiplyExact(x,y,out var r) ? r : throw new InexactResultException();
    /// <summary>Returns the exact quotient or throws when it cannot be represented.</summary>
    public static DRNumber128 DivideExact(DRNumber128 x, DRNumber128 y) =>
        TryDivideExact(x,y,out var r) ? r : throw new InexactResultException();

    static bool TryExact(DRNumber128 x, DRNumber128 y, Operation op, out DRNumber128 result)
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
