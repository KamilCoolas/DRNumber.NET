using System.Numerics;
using System.Runtime.CompilerServices;
using DRNumber;
using Rationals;

const int RandomCases = 1_000_000;
// A failed assertion must fail the executable without triggering a native crash report.
try
{
    RunTests(args);
}
catch (Exception exception)
{
    Console.Error.WriteLine(exception);
    Environment.ExitCode = 1;
}

static void RunTests(string[] args)
{
    AppContext.SetSwitch("DRNumber.BigIntegerOnly", args.Contains("--baseline"));
    int fuzz = Array.IndexOf(args, "--fuzz");
    if (fuzz >= 0)
    {
        BetaFuzzChecks.Run(int.Parse(args[fuzz + 1]), int.Parse(args[fuzz + 2]));
        return;
    }
    int stress = Array.IndexOf(args, "--resource-stress");
    if (stress >= 0)
    {
        BetaFuzzChecks.Stress(args[stress + 1]);
        return;
    }
    if (args.Contains("--window-only"))
    {
        CertifiedWindowChecks.Run();
        return;
    }
    if (args.Contains("--certified-ties"))
    {
        CertifiedTieChecks.Run();
        return;
    }
    if (args.Contains("--division-only") || args.Contains("--division-paths"))
    {
        DivisionChecks.Run(!args.Contains("--quick"), args.Contains("--division-paths"));
        return;
    }
    if (args.Contains("--rational-only") || args.Contains("--rational-paths"))
    {
        RationalArithmeticChecks.Run(!args.Contains("--quick"), args.Contains("--rational-paths"));
        return;
    }
    if (args.Contains("--wide-rounding-only") || args.Contains("--wide-rounding-paths"))
    {
        WideRoundingChecks.Run(args.Contains("--wide-rounding-paths"));
        return;
    }
    if (args.Contains("--conversion-text-only"))
    {
        ConversionTextChecks.Run();
        return;
    }
    if (args.Contains("--generic-math-only"))
    {
        GenericMathChecks.Run();
        return;
    }
    if (args.Contains("--resource-control-only"))
    {
        ResourceControlChecks.Run();
        return;
    }
    if (args.Contains("--exact-batch-only"))
    {
        ExactBatchChecks.Run();
        return;
    }
    if (args.Contains("--consolidation-only"))
    {
        ConsolidationChecks.Run();
        return;
    }
    if (args.Contains("--smoke"))
    {
        Check(Unsafe.SizeOf<DRNumber64>() == 8 && Unsafe.SizeOf<DRNumber128>() == 16, "struct size");
        ApiChecks.Run();
        GenericMathChecks.Run();
        ExactBatchChecks.Run();
        ResourceControlChecks.Run();
        ConsolidationChecks.Run();
        FractionChecks.Run();
        MiniFormatChecks.Run();
        CertifiedTieChecks.Run();
        DivisionChecks.Run(extended: false);
        RationalArithmeticChecks.Run(extended: false, trace: false);
        WideRoundingChecks.Run(trace: false);
        ConversionTextChecks.Run();
        return;
    }

    if (args.Contains("--fraction-only"))
    {
        FractionChecks.Run();
        return;
    }

    if (args.Contains("--rounding-audit-only"))
    {
        RoundingAudit.Run();
        CertifiedTieChecks.Run();
        return;
    }

    if (args.Contains("--acc-only"))
    {
        WideChecks.Accumulators(new Random(7));
        WideChecks.Statistics(new Random(8));
        WideChecks.Geometry(new Random(9));
        WideChecks.MathApi(new Random(10));
        return;
    }
    if (args.Contains("--wide-only"))
    {
        WideChecks.Run();
        return;
    }

    var f64 = new Layout(51,1023,28,6);
    var f128 = new Layout(111,16383,58,10);
    Check(Unsafe.SizeOf<DRNumber64>() == 8 && Unsafe.SizeOf<DRNumber128>() == 16, "struct size");
    ApiChecks.Run();
    GenericMathChecks.Run();
    ExactBatchChecks.Run();
    ResourceControlChecks.Run();
    ConsolidationChecks.Run();
    FractionChecks.Run();
    WideChecks.Run();
    OptimizationChecks.Run();

    Validate(f64, DRNumber64.FromFraction, x => x.Bits, x => DRNumber64.FromBits((ulong)x),
        x => x.AsFraction(), x => x.ToBytes(), x => DRNumber64.FromBytes(x),
        DRNumber64.FromDouble, x => x.ToDouble(), (a,b) => a+b,(a,b) => a-b,(a,b) => a*b,(a,b) => a/b,x=>x.Sqrt());
    Validate(f128, DRNumber128.FromFraction, x => x.Bits, DRNumber128.FromBits,
        x => x.AsFraction(), x => x.ToBytes(), x => DRNumber128.FromBytes(x),
        DRNumber128.FromDouble, x => x.ToDouble(), (a,b) => a+b,(a,b) => a-b,(a,b) => a*b,(a,b) => a/b,x=>x.Sqrt());

    int enumerated=0;
    for (int limit=1; limit<=12; limit++)
    for (int n=1; n<=31; n++)
    for (int d=1; d<=31; d++)
    {
        var neighbors=Oracle.Neighbors(n,d,limit);
        for (int p=0; p<=limit; p++)
        for (int q=1; q<=limit; q++)
        {
            if (p*d<=n*q) Check(p*neighbors.LD<=neighbors.LN*q,"enumerated lower bound");
            if (p*d>=n*q) Check(neighbors.HD!=0 && p*neighbors.HD>=neighbors.HN*q,"enumerated upper bound");
        }
        enumerated++;
    }
    Console.WriteLine($"PASS exhaustive small-field oracle grids: {enumerated:N0} queries");
    MiniFormatChecks.Run();
    ExtraChecks.Run();
    SearchHash.Run();
    PredicateChecks.Run();
    Int64Checks.Run();
}

static void Check(bool pass, string caseName)
{
    if (!pass) throw new InvalidOperationException(caseName);
}
static void Throws<E>(Action action) where E:Exception
{
    try { action(); } catch(E) { return; }
    throw new InvalidOperationException($"Expected {typeof(E).Name}");
}
static void Validate<T>(Layout f, Func<BigInteger,BigInteger,T> make, Func<T,UInt128> bits, Func<UInt128,T> raw,
    Func<T,(BigInteger N,BigInteger D)> fraction, Func<T,byte[]> bytes, Func<byte[],T> read,
    Func<double,T> fromDouble, Func<T,double> toDouble,
    Func<T,T,T> add,Func<T,T,T> sub,Func<T,T,T> mul,Func<T,T,T> div, Func<T,T> sqrt)
    where T:struct,IComparable<T>,IEquatable<T>
{
    string name=typeof(T).Name;
    var rng=new Random(20261130+f.Fraction);
    T zero=make(0,1), one=make(1,1);
    Check(bits(raw(f.Sign))==0 && bits(raw(f.Mode|f.Sign|1))==0 && bits(fromDouble(-0.0))==0,name+" zero");
    var minusZero = new byte[bytes(zero).Length];
    minusZero[0] = 0x40;
    Check(bytes(read(minusZero)).All(b=>b==0),name+" legacy signed zero bytes");
    var oneHex = f.Bias==1023 ? "1FF8000000000000" : "1FFF8000000000000000000000000000";
    Check(Convert.ToHexString(bytes(one))==oneHex,name+" network byte order");
    Check(bits(sub(one,one))==0 && bits(mul(zero,make(-1,1)))==0,name+" zero arithmetic");
    Check(BitConverter.DoubleToUInt64Bits(toDouble(zero))==0,name+" zero conversion");
    Throws<ArgumentException>(()=>raw(f.Mode));
    Throws<ArgumentException>(()=>raw((UInt128)(2*f.Bias+1)<<f.Fraction));
    Throws<ArgumentException>(()=>read(new byte[bytes(zero).Length-1]));
    Throws<DivideByZeroException>(()=>div(one,zero));
    Throws<DivideByZeroException>(()=>make(0,0));
    foreach (var x in new[]{double.NaN,double.PositiveInfinity,double.NegativeInfinity})
        Throws<ArgumentOutOfRangeException>(()=>fromDouble(x));
    var alternateOne=raw(f.Mode|((UInt128)2<<f.Field)|2);
    Check(bits(read(bytes(alternateOne)))==bits(alternateOne),name+" noncanonical nonzero round trip");
    if (f.Fraction > 51)
    {
        BigInteger d=BigInteger.One<<110;
        var above=make(d+(BigInteger.One<<57)+1,d);
        var below=make(d+(BigInteger.One<<57)-1,d);
        Check(toDouble(above)==double.BitIncrement(1) && toDouble(below)==1,name+" double midpoint");
    }
    Check(alternateOne.Equals(one) && one.Equals((object)alternateOne) &&
        alternateOne.CompareTo(one)==0 && alternateOne.GetHashCode()==one.GetHashCode() &&
        new HashSet<T>{one,alternateOne}.Count==1,name+" equivalent encodings");
    Check(make(-1,1).CompareTo(zero)<0 && make(3,2).CompareTo(one)>0,name+" ordering");
    Check(fraction(sqrt(make(9,49)))==(new BigInteger(3),new BigInteger(7)),name+" exact sqrt");

    BigInteger minDen=BigInteger.One << (f.Bias-1+f.Fraction);
    Check(bits(make(1,minDen))==1 && bits(make(-1,minDen*2))==0 &&
          bits(make(3,minDen*2))==2 && bits(make(5,minDen*2))==2,name+" underflow and ties");
    Check(bits(make(BigInteger.One<<f.Fraction,minDen))==UInt128.One<<f.Fraction &&
          bits(make((BigInteger.One<<(f.Fraction+1))-1,minDen*2))==UInt128.One<<f.Fraction,name+" normal boundary");
    var threshold=(BigInteger.One<<(f.Bias+1))-(BigInteger.One<<(f.Bias-f.Fraction-1));
    Check(bits(make(threshold-1,1))==f.MaxBinary,name+" max finite");
    Throws<OverflowException>(()=>make(threshold,1));
    Throws<OverflowException>(()=>make(-threshold,1));
    Check(!bits(make(1,2)).Has(f.Mode) && bits(make(1,3)).Has(f.Mode) &&
           !bits(mul(make(1,3),make(3,1))).Has(f.Mode),name+" mode transitions");

    for(int i=0;i<RandomCases;i++)
    {
        int a=rng.Next(-1023,1024), b=rng.Next(1,1024), c=rng.Next(1,1024);
        var x=make(a,b);
        var y=make(c,b);
        var r=new Rational(a,b);
        var s=new Rational(c,b);
        var (computed,reference)=(i&3) switch
        {
            0=>(add(x,y),r+s), 1=>(sub(x,y),r-s),
            2=>(mul(x,y),r*s), _=>(div(x,y),r/s)
        };
        var v=fraction(computed);
        Check(v.N*reference.Denominator==v.D*reference.Numerator,name+" randomized exact arithmetic");
        Check(Math.Sign(x.CompareTo(y))==Math.Sign(a.CompareTo(c)),name+" randomized comparison");
        if ((i&127)==0) Check(bits(read(bytes(computed)))==bits(computed),name+" randomized serialization");
    }
    Console.WriteLine($"PASS {name}: {RandomCases:N0} randomized Rationals comparisons and edge checks");

    int oracleCases=0;
    for (int i=0; i<800; i++)
    {
        BigInteger n=(BigInteger.One << (f.Field+12))+rng.NextInt64(1L<<50);
        BigInteger d=(BigInteger.One << (f.Field+9))+rng.NextInt64(1L<<50);
        if (i%2==0) n=-n;
        int exponent=i%4==0 ? rng.Next(f.MinRational-90,f.MaxRational+90) : rng.Next(-35,36);
        var p=Oracle.Scale(n,d,exponent);
        var q=Oracle.Scale(rng.Next(-1001,1002),rng.Next(1,1001),rng.Next(-5,5));
        T x=make(p.N,p.D),y=make(q.N,q.D);
        CheckOracle(x,p.N,p.D);
        var a=fraction(x); var b=fraction(y);
        switch(i&3)
        {
            case 0: CheckOracle(add(x,y),a.N*b.D+b.N*a.D,a.D*b.D); break;
            case 1: CheckOracle(sub(x,y),a.N*b.D-b.N*a.D,a.D*b.D); break;
            case 2: CheckOracle(mul(x,y),a.N*b.N,a.D*b.D); break;
            default: if(b.N!=0)
                CheckOracle(div(x,y),a.N*b.D*b.N.Sign,a.D*BigInteger.Abs(b.N)); break;
        }
    }
    // Work near the midpoint of adjacent binary encodings beyond rational range.
    for (int i=0;i<256;i++)
    {
        int exponent=f.Bias>1023 ? 1200 : 400;
        var word=((UInt128)(f.Bias+exponent)<<f.Fraction)|(ulong)rng.NextInt64(1L<<50);
        var a=Oracle.BinaryValue(word,f);
        var b=Oracle.BinaryValue(word+1,f);
        var midpoint=a.N*b.D+b.N*a.D;
        var denominator=2*a.D*b.D;
        foreach(int offset in new[]{-1,0,1})
        {
            var n=(midpoint<<160)+offset;
            var d=denominator<<160;
            CheckOracle(make(n,d),n,d);
        }
    }
    for (int i=0;i<30;i++)
    {
        BigInteger n=(BigInteger.One << f.Field)+rng.Next(1,500);
        BigInteger d=(BigInteger.One << f.Field)+rng.Next(1,500);
        var pair=Oracle.Neighbors(n,d,(BigInteger.One << f.Field)-1);
        var middleN=pair.LN*pair.HD+pair.HN*pair.LD;
        var middleD=2*pair.LD*pair.HD;
        CheckOracle(make(middleN,middleD),middleN,middleD);
    }
    for (int i=0;i<256;i++)
    {
        int exponent = i%2==0 ? f.Bias/2 : -f.Bias/2;
        int offset = rng.Next(-14,15);
        var x = Oracle.Scale(rng.Next(-0x400000,0x400001),1,exponent);
        var y = Oracle.Scale(rng.Next(-0x400000,0x400001),1,exponent+offset);
        T a=make(x.N,x.D), b=make(y.N,y.D);
        CheckOracle(add(a,b),x.N*y.D+y.N*x.D,x.D*y.D);
        CheckOracle(sub(a,b),x.N*y.D-y.N*x.D,x.D*y.D);
        // Keep the product within range in tests at both ends of the scale.
        var factor=Oracle.Scale(rng.Next(-31,32),1,rng.Next(-7,8));
        CheckOracle(mul(a,make(factor.N,factor.D)),x.N*factor.N,x.D*factor.D);
    }
    var almostMin=Oracle.BinaryValue(2,f);
    var oneHalf=make(1,2);
    Check(bits(mul(make(almostMin.N,almostMin.D),oneHalf))==1,name+" exact binary subnormal");
    var min=make(1,minDen);
    Check(bits(mul(min,oneHalf))==0,name+" inexact subnormal fallback");
    Check(bits(sub(one,zero))==bits(one) && bits(sub(zero,zero))==0,name+" zero subtraction");
    foreach(int e in new[]{-f.Bias/2,f.Bias/2})
    foreach(int offset in new[]{3,4,5})
    foreach(int sign in new[]{-1,1})
    {
        var a=Oracle.Scale(sign,1,e);
        var b=Oracle.Scale(sign*offset,1,e-f.Fraction-3);
        T x=make(a.N,a.D), y=make(b.N,b.D);
        CheckOracle(add(x,y),a.N*b.D+b.N*a.D,a.D*b.D);
        CheckOracle(sub(x,y),a.N*b.D-b.N*a.D,a.D*b.D);
        var factor=Oracle.Scale((BigInteger.One << f.Fraction)+1,1,-f.Fraction);
        T k=make(factor.N,factor.D);
        var t=Oracle.Scale(a.N*((BigInteger.One<<f.Fraction)+3),a.D,-f.Fraction);
        T z=make(t.N,t.D);
        CheckOracle(mul(z,k),t.N*factor.N,t.D*factor.D);
    }
    if (f.Fraction==51)
    {
        // Both inputs are binary. The exact sum is closer to a stored rational.
        T x=raw(0x1ffabcca5b13fc63), y=raw(0x1f3afe44820fa5f2);
        var a=fraction(x); var b=fraction(y);
        T z=add(x,y);
        Check(bits(z).Has(f.Mode),name+" binary inputs can require rational mode");
        CheckOracle(z,a.N*b.D+b.N*a.D,a.D*b.D);
    }
    for (int i=0;i<100;i++)
    {
        int p=rng.Next(1<<24,1<<25)|1, q=rng.Next(1<<24,1<<25)|1;
        int e=i%2==0?25:f.Bias/2;
        var a=Oracle.Scale(p,q,e);
        var b=Oracle.Scale(q,p,-e);
        T x=make(a.N,a.D), y=make(b.N,b.D);
        a=fraction(x);
        b=fraction(y);
        CheckOracle(mul(x,y),a.N*b.N,a.D*b.D);
        CheckOracle(div(x,y),a.N*b.D,a.D*b.N);
    }
    for (int i=0;i<30;i++)
    {
        var large = BigInteger.One << (f.Fraction+12);
        var small = BigInteger.One << (f.Field-1);
        // Initial denominator may exceed 64 bits while numerator fits.
        CheckOracle(make(small+i,large+2*i+1),small+i,large+2*i+1);
    }
    // Cover targets for which shifted operands fit in UInt128 but candidate
    // products no longer fit, as well as neighboring cases that fall back.
    for (int i=0;i<240;i++)
    {
        int length=f.Field+1+(i%3)*13;
        BigInteger n=(BigInteger.One<<length)+(ulong)rng.NextInt64(1L<<55)*2+1;
        BigInteger d=(BigInteger.One<<length)+(ulong)rng.NextInt64(1L<<55)*2+1;
        var (sn,sd)=Oracle.Scale(i%2==0?n:-n,d,i%17-8);
        CheckOracle(make(sn,sd),sn,sd);
    }
    CheckOracle(zero,0,1);
    Console.WriteLine($"PASS {name}: {oracleCases:N0} independent whole-format rounding checks");
    void CheckOracle(T actual, BigInteger n, BigInteger d)
    {
        UInt128 expected=Oracle.Nearest(n,d,f);
        var observed=bits(actual);
        if (observed!=expected)
            throw new InvalidOperationException($"{name}, {n}/{d}, expected {expected:X}, actual {observed:X}");
        oracleCases++;
    }
}
static class BitsExtension
{
    public static bool Has(this UInt128 value, UInt128 mask)=>(value&mask)!=0;
}
