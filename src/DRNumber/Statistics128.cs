using System.Numerics;

namespace DRNumber;

/// <summary>Statistics on stored DRNumber128 values with one rounding per output.</summary>
public static class Statistics128
{
    /// <summary>Exact numerator / denominator * 2^exponent, awaiting a single rounding.</summary>
    internal readonly record struct Exact(BigInteger Numerator,BigInteger Denominator,int Exponent)
    {
        public DRNumber128 To128(Rounding rounding) => Encode(Numerator,Denominator,Exponent,rounding);

        public DRNumber64 To64(Rounding rounding)
        {
            if (Numerator.IsZero) return default;
            return DRNumber64.FromFraction(Numerator<<Math.Max(0,Exponent),Denominator<<Math.Max(0,-Exponent),rounding);
        }
    }

    /// <summary>Computes shared paired statistics for equal-length, non-empty spans.</summary>
    public static BatchStatistics<DRNumber128> Summarize(ReadOnlySpan<DRNumber128> x, ReadOnlySpan<DRNumber128> y,
        Rounding rounding = Rounding.BestFraction)
    {
        if (x.IsEmpty) throw new ArgumentException("At least one pair is required.", nameof(x));
        return ExactMoments.Capture(x, y).ToStatistics128(rounding);
    }


    /// <summary>Computes complete paired statistics with cooperative cancellation between batches.</summary>
    public static BatchStatistics<DRNumber128> Summarize(ReadOnlySpan<DRNumber128> x, ReadOnlySpan<DRNumber128> y,
        Rounding rounding, CancellationToken cancellationToken)
    {
        if (!cancellationToken.CanBeCanceled) return Summarize(x, y, rounding);
        ExactBatch.EqualLengths(x.Length, y.Length);
        if (x.IsEmpty) throw new ArgumentException("At least one pair is required.", nameof(x));
        var state = new ExactMoments();
        for (int offset = 0; offset < x.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int length = Math.Min(64, x.Length - offset);
            state.AddRange(x.Slice(offset, length), y.Slice(offset, length));
            offset += length;
        }
        cancellationToken.ThrowIfCancellationRequested();
        var result = state.Snapshot().ToStatistics128(rounding);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    /// <summary>Arithmetic mean with one rounding.</summary>
    public static DRNumber128 Mean(ReadOnlySpan<DRNumber128> values, Rounding rounding = Rounding.BestFraction)
    {
        if (values.IsEmpty) throw new ArgumentException("At least one value is required.",nameof(values));
        var accumulator=new ExactAccumulator();
        foreach (var value in values) accumulator.Add(value);
        var (n,d)=accumulator.ToFraction();
        return n.IsZero ? default : DRNumber128.FromFraction(n,d*values.Length,rounding);
    }

    /// <summary>Population variance, with division by the count.</summary>
    public static DRNumber128 PopulationVariance(ReadOnlySpan<DRNumber128> values, Rounding rounding = Rounding.BestFraction)
    {
        if (values.IsEmpty) throw new ArgumentException("At least one value is required.",nameof(values));
        return Variance(values,false,rounding);
    }

    /// <summary>Sample variance, with division by count minus one.</summary>
    public static DRNumber128 SampleVariance(ReadOnlySpan<DRNumber128> values, Rounding rounding = Rounding.BestFraction)
    {
        if (values.Length<2) throw new ArgumentException("At least two values are required.",nameof(values));
        return Variance(values,true,rounding);
    }

    /// <summary>Population covariance, with division by the count.</summary>
    public static DRNumber128 PopulationCovariance(ReadOnlySpan<DRNumber128> x,ReadOnlySpan<DRNumber128> y,
        Rounding rounding = Rounding.BestFraction)
    {
        if (x.IsEmpty || x.Length!=y.Length) throw new ArgumentException("Two equal-length non-empty spans are required.");
        return CovarianceExact(x,y,false).To128(rounding);
    }

    /// <summary>Sample covariance, with division by count minus one.</summary>
    public static DRNumber128 SampleCovariance(ReadOnlySpan<DRNumber128> x,ReadOnlySpan<DRNumber128> y,
        Rounding rounding = Rounding.BestFraction)
    {
        if (x.Length<2 || x.Length!=y.Length) throw new ArgumentException("Two equal-length spans with at least two samples are required.");
        return CovarianceExact(x,y,true).To128(rounding);
    }

    /// <summary>Ordinary least squares with an intercept, returned at the first x coordinate.</summary>
    /// <exception cref="ArithmeticException">The stored x values have zero variance.</exception>
    public static (DRNumber128 Slope, DRNumber128 ValueAtFirstX) FitLine(
        ReadOnlySpan<DRNumber128> x, ReadOnlySpan<DRNumber128> y, Rounding rounding = Rounding.BestFraction)
    {
        var (slope,value)=FitExact(x,y);
        return (slope.To128(rounding),value.To128(rounding));
    }

    static DRNumber128 Variance(ReadOnlySpan<DRNumber128> values,bool sample,Rounding rounding)
    {
        if (TryMoments(values,default,out var grid,out _,out var moments))
            return FinishVariance(values.Length,moments.X,moments.XX,grid.Denominator,grid.Exponent,sample).To128(rounding);
        if (rounding==Rounding.BestFraction && TryVarianceBounds(values,sample,out var rounded))
            return rounded;
        var wide=VarianceTree(values);
        return FinishVariance(values.Length,wide.Sum,wide.Squares,wide.Denominator,wide.Exponent,sample).To128(rounding);
    }

    internal static Exact VarianceExact(ReadOnlySpan<DRNumber128> values,bool sample)
    {
        if (TryMoments(values,default,out var grid,out _,out var moments))
            return FinishVariance(values.Length,moments.X,moments.XX,grid.Denominator,grid.Exponent,sample);
        var wide=VarianceTree(values);
        return FinishVariance(values.Length,wide.Sum,wide.Squares,wide.Denominator,wide.Exponent,sample);
    }

    internal static Exact CovarianceExact(ReadOnlySpan<DRNumber128> x,ReadOnlySpan<DRNumber128> y,bool sample)
    {
        int count=x.Length;
        Moments m;
        BigInteger xDen,yDen;
        int xExp,yExp;
        if (TryMoments(x,y,out var gx,out var gy,out m))
            (xDen,xExp,yDen,yExp)=(gx.Denominator,gx.Exponent,gy.Denominator,gy.Exponent);
        else
        {
            var wideX=WideGrid(x);
            var wideY=WideGrid(y);
            m=WideGridMoments(x,y,wideX,wideY);
            (xDen,xExp,yDen,yExp)=(wideX.Denominator,wideX.Exponent,wideY.Denominator,wideY.Exponent);
        }
        return new(count*m.XY-m.X*m.Y,(BigInteger)count*(sample?count-1:count)*xDen*yDen,xExp+yExp);
    }

    internal static (Exact Slope,Exact ValueAtFirstX) FitExact(ReadOnlySpan<DRNumber128> x,ReadOnlySpan<DRNumber128> y)
    {
        if (x.Length<2 || x.Length!=y.Length)
            throw new ArgumentException("Two equal-length spans with at least two samples are required.");
        if (TryMoments(x,y,out var gx,out var gy,out var moments))
            return FinishFit(x.Length,moments,gx.Denominator,gx.Exponent,gy.Denominator,gy.Exponent);
        var wideX=WideGrid(x);
        var wideY=WideGrid(y);
        moments=WideGridMoments(x,y,wideX,wideY);
        return FinishFit(x.Length,moments,wideX.Denominator,wideX.Exponent,wideY.Denominator,wideY.Exponent);
    }

    static Exact FinishVariance(int count,BigInteger sum,BigInteger squares,BigInteger den,int exponent,bool sample)
    {
        BigInteger numerator=count*squares-sum*sum;
        return new(numerator,(BigInteger)count*(sample?count-1:count)*den*den,2*exponent);
    }

    static (Exact Slope,Exact ValueAtFirstX) FinishFit(int count,Moments m,
        BigInteger xDen,int xExponent,BigInteger yDen,int yExponent)
    {
        BigInteger denominator=count*m.XX-m.X*m.X;
        if (denominator.IsZero) throw new ArithmeticException("Zero variance.");
        BigInteger numerator=count*m.XY-m.X*m.Y;
        var slope=new Exact(numerator*xDen,denominator*yDen,yExponent-xExponent);
        BigInteger scaledDen=count*denominator;
        // Evaluate at x[0] with the exact slope numerator and denominator.
        BigInteger prediction=m.Y*denominator-numerator*m.X+scaledDen*m.FirstY;
        return (slope,new(prediction,scaledDen*yDen,yExponent));
    }

    readonly record struct Grid(ulong Denominator,int Exponent);
    readonly record struct Moments(BigInteger X,BigInteger Y,BigInteger XX,BigInteger XY,BigInteger FirstY);

    static bool TryMoments(ReadOnlySpan<DRNumber128> x,ReadOnlySpan<DRNumber128> y,
        out Grid gx,out Grid gy,out Moments result)
    {
        gx=default; gy=default; result=default;
        if (!TryGrid(x,out gx) || !TryTicks(x[0],gx,out Int128 x0)) return false;
        Int128 y0=0;
        if (!y.IsEmpty && (!TryGrid(y,out gy) || !TryTicks(y[0],gy,out y0))) return false;

        Int128 sx=0, sy=0, sxx=0, sxy=0;
        // Allow each product up to 2^(124 - length(count)); the sums then
        // fit in Int128 even with a mixture of signs.
        Int128 bound=(Int128)1<<((124-(32-int.LeadingZeroCount(x.Length)))/2);
        for (int i=0;i<x.Length;i++)
        {
            if (!TryTicks(x[i],gx,out Int128 tx)) return false;
            Int128 dx=tx-x0, dy=0;
            if (!y.IsEmpty)
            {
                if (!TryTicks(y[i],gy,out Int128 ty)) return false;
                dy=ty-y0;
            }
            if (Int128.Abs(dx)>bound || Int128.Abs(dy)>bound)
                return TryWideMoments(x,y,i,gx,gy,x0,new((BigInteger)sx,(BigInteger)sy,
                    (BigInteger)sxx,(BigInteger)sxy,(BigInteger)y0),out result);
            sx+=dx; sxx+=dx*dx;
            sy+=dy; sxy+=dx*dy;
        }
        result=new((BigInteger)sx,(BigInteger)sy,(BigInteger)sxx,(BigInteger)sxy,(BigInteger)y0);
        return true;
    }

    static bool TryWideMoments(ReadOnlySpan<DRNumber128> x,ReadOnlySpan<DRNumber128> y,int start,
        Grid gx,Grid gy,Int128 x0,Moments prefix,out Moments result)
    {
        result=default;
        var (sx,sy,sxx,sxy,y0)=prefix;
        for (int i=start;i<x.Length;i++)
        {
            if (!TryTicks(x[i],gx,out Int128 tx)) return false;
            BigInteger dx=(BigInteger)(tx-x0);
            sx+=dx; sxx+=dx*dx;
            if (!y.IsEmpty)
            {
                if (!TryTicks(y[i],gy,out Int128 ty)) return false;
                BigInteger dy=(BigInteger)(ty-(Int128)y0);
                sy+=dy; sxy+=dx*dy;
            }
        }
        result=new(sx,sy,sxx,sxy,y0);
        return true;
    }

    static bool TryGrid(ReadOnlySpan<DRNumber128> values,out Grid grid)
    {
        ulong denominator=1;
        int exponent=int.MaxValue;
        foreach (var value in values)
        {
            Parts(value,out _,out var n,out ulong d,out int e);
            if (n==0) continue;
            exponent=Math.Min(exponent,e);
            if (d==1 || denominator==d) continue;
            ulong factor=d/FixedWidth.Gcd64(denominator,d);
            if (denominator>ulong.MaxValue/factor)
            {
                grid=default;
                return false;
            }
            denominator*=factor;
        }
        grid=new(denominator,exponent==int.MaxValue?0:exponent);
        return true;
    }

    static bool TryTicks(DRNumber128 value,Grid grid,out Int128 ticks)
    {
        Parts(value,out bool negative,out var n,out ulong d,out int e);
        ticks=0;
        if (n==0) return true;
        int shift=e-grid.Exponent;
        ulong factor=grid.Denominator/d;
        int factorBits=factor==1 ? 0 : FixedWidth.Length(factor);
        // Reserve a bit so the difference of two signed coordinates fits too.
        if (FixedWidth.Length(n)+factorBits+shift>126) return false;
        var magnitude=(Int128)(n*factor<<shift);
        ticks=negative?-magnitude:magnitude;
        return true;
    }

    static void Parts(DRNumber128 x,out bool negative,out UInt128 n,out ulong d,out int exponent)
    {
        x.Parts(out negative,out n,out d,out exponent);
        if (n==0) return;
        int power=(int)UInt128.TrailingZeroCount(n);
        int divisorPower=BitOperations.TrailingZeroCount(d);
        n>>=power;
        d>>=divisorPower;
        exponent+=power-divisorPower;
    }

    static DRNumber128 Encode(BigInteger n,BigInteger d,int exponent,Rounding rounding)
    {
        if (n.IsZero) return default;
        if (n.GetBitLength()<=127 && d.GetBitLength()<=128 &&
            DRNumber128.TryEncodeAccumulated(n.Sign<0,(UInt128)BigInteger.Abs(n),(UInt128)d,exponent,rounding,out var value))
            return value;
        return DRNumber128.FromFraction(n<<Math.Max(0,exponent),d<<Math.Max(0,-exponent),rounding);
    }

    readonly record struct VarianceBlock(BigInteger Sum,BigInteger Squares,BigInteger Denominator,int Exponent);

    static bool TryVarianceBounds(ReadOnlySpan<DRNumber128> values,bool sample,out DRNumber128 result)
    {
        result=default;
        int top=int.MinValue;
        foreach (var value in values)
        {
            Parts(value,out _,out var n,out ulong d,out int e);
            if (n!=0) top=Math.Max(top,e+FixedWidth.Length(n)-FixedWidth.Length(d));
        }
        if (top==int.MinValue) return true;
        // A 192-bit dyadic grid bounds the input without building its common
        // rational denominator. Leave wide-offset or exact cases to the tree
        // if the resulting interval is too wide to certify a rounding.
        int quantum=top-192;
        BigInteger origin=FloorTick(values[0],quantum);
        BigInteger min=0,max=0,sum=0,squares=0;
        for(int i=1;i<values.Length;i++)
        {
            BigInteger tick=FloorTick(values[i],quantum)-origin;
            if(tick<min) min=tick;
            if(tick>max) max=tick;
            sum+=tick; squares+=tick*tick;
        }
        int count=values.Length;
        BigInteger center=count*squares-sum*sum;
        // Each exact pair difference is within one tick of the grid
        // difference. Its square moves by at most 2*range+1.
        BigInteger bound=(BigInteger)count*(count-1)/2*(2*(max-min)+1);
        BigInteger den=(BigInteger)count*(sample?count-1:count);
        try
        {
            var low=Encode(BigInteger.Max(0,center-bound),den,2*quantum,Rounding.BestFraction);
            var high=Encode(center+bound,den,2*quantum,Rounding.BestFraction);
            if (low.Bits!=high.Bits) return false;
            result=low;
            return true;
        }
        catch (OverflowException) { return false; }

        static BigInteger FloorTick(DRNumber128 value,int quantum)
        {
            Parts(value,out bool negative,out var n,out ulong d,out int e);
            if(n==0) return BigInteger.Zero;
            int scale=e-quantum;
            if(scale<0 && FixedWidth.Length(n)<=-scale) return negative?-BigInteger.One:BigInteger.Zero;
            var tick=BigInteger.DivRem((BigInteger)n<<Math.Max(0,scale),(BigInteger)d<<Math.Max(0,-scale),
                out var remainder);
            return negative ? (remainder.IsZero?-tick:-tick-1) : tick;
        }
    }

    // Merge blocks on successively larger grids. No sample needs to be
    // multiplied by the entire denominator of the input span.
    static VarianceBlock VarianceTree(ReadOnlySpan<DRNumber128> values)
    {
        if (values.Length==1)
        {
            Parts(values[0],out bool negative,out var n,out ulong d,out int e);
            BigInteger ticks=(BigInteger)n;
            return new(negative?-ticks:ticks,ticks*ticks,d,e);
        }
        int half=values.Length/2;
        var a=VarianceTree(values[..half]);
        var b=VarianceTree(values[half..]);
        if (a.Squares.IsZero) return b;
        if (b.Squares.IsZero) return a;
        if (a.Exponent==b.Exponent && a.Denominator==b.Denominator)
            return new(a.Sum+b.Sum,a.Squares+b.Squares,a.Denominator,a.Exponent);
        BigInteger common=BigInteger.GreatestCommonDivisor(a.Denominator,b.Denominator);
        BigInteger left=b.Denominator/common, right=a.Denominator/common;
        BigInteger denominator=a.Denominator*left;
        int exponent=Math.Min(a.Exponent,b.Exponent);
        left<<=a.Exponent-exponent;
        right<<=b.Exponent-exponent;
        return new(a.Sum*left+b.Sum*right,a.Squares*(left*left)+b.Squares*(right*right),denominator,exponent);
    }

    static (BigInteger Denominator,int Exponent) WideGrid(ReadOnlySpan<DRNumber128> values)
    {
        BigInteger denominator=BigInteger.One;
        int exponent=int.MaxValue;
        foreach (var value in values)
        {
            Parts(value,out _,out var n,out ulong d,out int e);
            if (n==0) continue;
            exponent=Math.Min(exponent,e);
            if (d!=1)
            {
                ulong remainder=(ulong)(denominator%d);
                if (remainder!=0) denominator*=d/FixedWidth.Gcd64(d,remainder);
            }
        }
        return (denominator,exponent==int.MaxValue?0:exponent);
    }

    static Moments WideGridMoments(ReadOnlySpan<DRNumber128> x, ReadOnlySpan<DRNumber128> y,
        (BigInteger Denominator,int Exponent) gx,(BigInteger Denominator,int Exponent) gy)
    {
        static BigInteger Ticks(DRNumber128 value,(BigInteger Denominator,int Exponent) grid)
        {
            Parts(value,out bool negative,out var n,out ulong d,out int e);
            if (n==0) return BigInteger.Zero;
            BigInteger ticks=((BigInteger)n*(d==1?grid.Denominator:grid.Denominator/d))<<(e-grid.Exponent);
            return negative?-ticks:ticks;
        }

        BigInteger x0=Ticks(x[0],gx), y0=y.IsEmpty?BigInteger.Zero:Ticks(y[0],gy);
        BigInteger sx=0,sy=0,sxx=0,sxy=0;
        // All terms now share their axis denominator. The loop can accumulate
        // integers, eliminating fractional normalization on every operation.
        for(int i=1;i<x.Length;i++)
        {
            BigInteger dx=Ticks(x[i],gx)-x0;
            sx+=dx; sxx+=dx*dx;
            if (!y.IsEmpty)
            {
                BigInteger dy=Ticks(y[i],gy)-y0;
                sy+=dy; sxy+=dx*dy;
            }
        }
        return new(sx,sy,sxx,sxy,y0);
    }
}
