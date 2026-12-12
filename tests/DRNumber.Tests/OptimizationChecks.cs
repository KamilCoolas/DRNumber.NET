using System.Numerics;
using DRNumber;
using Rationals;

static class OptimizationChecks
{
    static readonly Layout Wide=new(111,16383,58,10);

    internal static void Run()
    {
        CheckAccumulator();
        CheckStatistics();
        Console.WriteLine("PASS optimized accumulator and statistics on fixed grids, wide fallbacks and boundary cases");
    }

    static void CheckAccumulator()
    {
        var sum=new ExactAccumulator();
        // Padded 112-bit binary significands must stay compact when multiplied.
        sum.AddProduct(DRNumber128.FromFraction(7,16),DRNumber128.FromFraction(-5,32));
        Check(!sum.IsWide && sum.ToFraction()==(-35,512),"dyadic product");
        sum.Clear();
        var a=DRNumber128.FromFraction(17,(1L<<43)+9);
        var b=DRNumber128.FromFraction(13,(1L<<44)+7);
        for(int i=0;i<31;i++) sum.AddProduct(a,b);
        var reference=Read(a)*Read(b)*new Rational(31);
        Check(!sum.IsWide && Same(sum.ToFraction(),reference),"UInt128 denominator");
        Check(sum.ToDRNumber128().Bits==Oracle.Nearest(reference.Numerator,reference.Denominator,Wide),
            "UInt128 denominator final rounding");

        // Two dyadics far enough apart to promote, followed by cancellation.
        var large=DRNumber128.FromBigInteger(BigInteger.One<<700);
        sum.Clear();
        sum.Add(large);
        sum.Add(a);
        sum.Subtract(large);
        Check(sum.IsWide && Same(sum.ToFraction(),Read(a)), "wide cancellation");
        sum.Subtract(a);
        sum.Add(b);
        Check(Same(sum.ToFraction(),Read(b)), "restart after wide zero");
        sum.Clear();
        Check(sum.IsZero && !sum.IsWide, "clear accumulator");

        sum.Add(DRNumber128.FromFraction(-3,BigInteger.One<<16493));
        Check(sum.ToDRNumber128().Bits==DRNumber128.FromFraction(-3,BigInteger.One<<16493).Bits,
            "subnormal rounding fallback");
        sum.AddProduct(large,large);
        Throws<OverflowException>(()=>sum.ToDRNumber64());
    }

    static void CheckStatistics()
    {
        var rng=new Random(13013);
        for(int i=0;i<80;i++)
        {
            var x=new DRNumber128[3+i%9];
            var y=new DRNumber128[x.Length];
            for(int j=0;j<x.Length;j++)
            {
                var shift=(BigInteger.One<<(i%4==0?700:42))*((i&1)==0?1:-1);
                int denominator=i%4==1? 1_000_000_007+2*j : 7+(i%3);
                x[j]=DRNumber128.FromFraction(shift*denominator+j+1,denominator);
                if (i%4==0)
                    x[j]=DRNumber128.FromFraction(shift*(j+1),denominator);
                y[j]=DRNumber128.FromFraction(rng.Next(-3000,3001),i%4==2 ? (1L<<43)+9 : 11);
            }
            CheckData(x,y);
        }
        CheckData([DRNumber128.One,-DRNumber128.One,DRNumber128.FromFraction(5,7)],
            [DRNumber128.Zero,DRNumber128.FromFraction(1,3),DRNumber128.FromFraction(7,13)]);
        var constant=new[]{DRNumber128.One,DRNumber128.One};
        Check(Statistics128.PopulationVariance(constant).Bits==0,"constant variance");
        Throws<ArithmeticException>(()=>Statistics128.FitLine(constant,constant));
        Throws<ArgumentException>(()=>Statistics128.FitLine(constant,[DRNumber128.One]));
        Throws<ArgumentException>(()=>Statistics128.PopulationVariance([]));
    }

    static void CheckData(DRNumber128[] x,DRNumber128[] y)
    {
        var rx=Array.ConvertAll(x,Read);
        var ry=Array.ConvertAll(y,Read);
        Rational xx=Rational.Zero,xy=Rational.Zero, sy=Rational.Zero,sx=Rational.Zero;
        for(int i=0;i<x.Length;i++)
        {
            sx=(sx+rx[i]).CanonicalForm;
            sy=(sy+ry[i]).CanonicalForm;
            for(int j=0;j<i;j++)
            {
                Rational dx=rx[i]-rx[j],dy=ry[i]-ry[j];
                xx=(xx+dx*dx).CanonicalForm;
                xy=(xy+dx*dy).CanonicalForm;
            }
        }
        var count=new Rational(x.Length);
        foreach (var policy in new[]{Rounding.BestFraction,Rounding.Binary})
        {
            Verify(Statistics128.PopulationVariance(x,policy),xx/(count*count),policy,"variance");
            if(xx.Sign==0) continue;
            Rational slope=(xy/xx).CanonicalForm;
            var (actualSlope,actualPrediction)=Statistics128.FitLine(x,y,policy);
            Verify(actualSlope,slope,policy,"slope");
            Verify(actualPrediction,(sy-slope*sx)/count+slope*rx[0],policy,"prediction");
        }
    }

    static void Verify(DRNumber128 value,Rational exact,Rounding policy,string detail)
    {
        exact=exact.CanonicalForm;
        var best=Oracle.Nearest(exact.Numerator,exact.Denominator,Wide);
        UInt128 expected=policy==Rounding.BestFraction || Same(DRNumber128.FromBits(best).AsFraction(),exact)
            ? best : Oracle.NearestBinary(exact.Numerator,exact.Denominator,Wide);
        Check(value.Bits==expected,detail+" rounded from exact moments");
    }

    static Rational Read(DRNumber128 x)
    {
        var (n,d)=x.AsFraction();
        return new Rational(n,d);
    }

    static bool Same((BigInteger N,BigInteger D) value,Rational expected) =>
        value.N*expected.Denominator==value.D*expected.Numerator;

    static void Check(bool success,string detail)
    {
        if(!success) throw new InvalidOperationException(detail);
    }

    static void Throws<T>(Action action) where T:Exception
    {
        try { action(); }
        catch(T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}");
    }
}
