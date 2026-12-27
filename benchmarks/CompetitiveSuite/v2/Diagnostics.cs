using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using DRNumber;
using PeterO.Numbers;
using Rationals;

internal static partial class PhasePanel
{
    // One typed delegate per task. The result escapes after stopping the clock.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static double Interval<T>(Func<T> run,int count,out long bytes)
    {
        T last=default!;
        long before=GC.GetAllocatedBytesForCurrentThread();
        long t=Stopwatch.GetTimestamp();
        for(int i=0;i<count;i++) last=run();
        double ns=Stopwatch.GetElapsedTime(t).TotalNanoseconds;
        bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        GC.KeepAlive(last);
        return ns;
    }

    internal static void Time<T>(string scenario,string method,Func<T> run,int ops=1)
    {
        int count=1;
        run();
        while(count<262144 && Interval(run,count,out _) < 2_000_000) count*=2;
        for(int j=-4;j<12;j++)
        {
            double ns=Interval(run,count,out long bytes);
            if(j>=0) Console.WriteLine($"{scenario},{method},{j},{count},{ops},{ns},{bytes}");
        }
    }

    static void Require(bool ok)
    {
        if(!ok) throw new InvalidDataException("Reference disagrees");
    }
    static ExactRatio Q((BigInteger N,BigInteger D) f) => ExactRatio.Create(f.N,f.D);

    internal static void Run()
    {
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        foreach(string name in new[]{"changing-sum","changing-64","mixed-64","repeated-64","covariance"})
        {
            if(name=="covariance")
            {
                var (_,x,y)=CompetitiveCases.Get(name);
                var a=CompetitiveMath.Load<DRNumber64>(x);
                var b=CompetitiveMath.Load<DRNumber64>(y);
                var expected=CompetitiveMath.Exact(CompetitiveOperation.Covariance,
                    Array.ConvertAll(a,z=>Q(z.AsFraction())),Array.ConvertAll(b,z=>Q(z.AsFraction())));
                ExactMoments State()
                {
                    var m=new ExactMoments();
                    m.AddRange(a,b);
                    return m;
                }
                var totals=State();
                var snap=totals.Snapshot();
                var n=new ExactRatio(x.Length,1);
                ExactRatio Reduce() => (n*Q(snap.SumXY)-Q(snap.SumX)*Q(snap.SumY))/(n*n);
                Require(expected==Reduce());
                var enc=DRNumber64.FromFraction(expected.N,expected.D);
                Require(Statistics64.PopulationCovariance(a,b)==enc);
                Console.Error.WriteLine($"{name} exact inputs {x.Where((v,i)=>v.Ratio==Q(a[i].AsFraction())).Count()+y.Where((v,i)=>v.Ratio==Q(b[i].AsFraction())).Count()}/{2*a.Length}");
                Time(name,"DR64.full",()=>Statistics64.PopulationCovariance(CompetitiveMath.Load<DRNumber64>(x),CompetitiveMath.Load<DRNumber64>(y)));
                Time(name,"DR64.prepared",()=>Statistics64.PopulationCovariance(a,b));
                Time(name,"DR64.create",()=>(CompetitiveMath.Load<DRNumber64>(x),CompetitiveMath.Load<DRNumber64>(y)));
                Time(name,"moments.accumulate",State);
                Time(name,"moments.snapshot",totals.Snapshot);
                Time(name,"moments.reduce",Reduce);
                Encode(name,expected);
                continue;
            }

            var app=new ApplicationPanel{Scenario=name};
            app.Setup();
            try
            {
                // Use the actual historical source, methods and correctness audit.
                var src=(CompetitiveOperand[])typeof(ApplicationPanel).GetField("source",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(app)!;
                var stream=Console.Out;
                try { Console.SetOut(Console.Error); app.Audit(); app.NativeMemory(); }
                finally { Console.SetOut(stream); }
                var input=CompetitiveMath.Load<DRNumber64>(src);
                var input128=CompetitiveMath.Load<DRNumber128>(src);
                var q=Q(app.ManagedPrepared());
                ExactAccumulator Sum64()
                {
                    var total=new ExactAccumulator();
                    total.AddRange(input);
                    return total;
                }
                ExactAccumulator Sum128()
                {
                    var total=new ExactAccumulator();
                    total.AddRange(input128);
                    return total;
                }
                var sum=Sum64();
                Require(Q(sum.ToFraction())==q && Q(Sum128().ToFraction())==q);
                Console.Error.WriteLine($"{name} wide={sum.IsWide}");
                Time(name,"DR64.full",app.Dr64Full);
                Time(name,"DR128.full",app.Dr128Full);
                Time(name,"GMP.full",app.GmpFull);
                Time(name,"binary128.full",app.QuadFull);
                Time(name,"BigInteger.full",app.ManagedFull);
                Time(name,"double.full",app.DoubleFull);
                Time(name,"decimal.full",app.DecimalFull);
                Time(name,"Rationals.full",app.RationalsFull);
                Time(name,"ERational.full",app.PeterFull);
                Time(name,"DR64.create",()=>CompetitiveMath.Load<DRNumber64>(src));
                Time(name,"DR128.create",()=>CompetitiveMath.Load<DRNumber128>(src));
                Time(name,"DR64.prepared",app.Dr64Prepared);
                Time(name,"DR128.prepared",app.Dr128Prepared);
                Time(name,"DR64.accumulate",Sum64);
                Time(name,"DR128.accumulate",Sum128);
                Time(name,"DR64.reduce-export",sum.ToFraction);
                Time(name,"GMP.prepared-export",app.GmpPrepared);
                Time(name,"binary128.prepared",app.QuadPrepared);
                Time(name,"BigInteger.prepared",app.ManagedPrepared);
                Time(name,"DR64.state-best",sum.ToDRNumber64);
                Time(name,"DR64.state-binary",()=>sum.ToDRNumber64(Rounding.Binary));
                Encode(name,q);
                Rational[] R() => Array.ConvertAll(src,v=>new Rational(v.N,v.D));
                ERational[] E() => Array.ConvertAll(src,v=>ERational.Create(v.N,v.D));
                var rs=R();
                var es=E();
                Rational RawR()
                {
                    var s=Rational.Zero;
                    foreach(var z in rs) s=s.Denominator==z.Denominator ? new Rational(s.Numerator+z.Numerator,s.Denominator) : s+z;
                    return s;
                }
                ERational RawE(int period,bool shared)
                {
                    var s=ERational.Zero;
                    for(int i=0;i<es.Length;i++)
                    {
                        var z=es[i];
                        s=shared && s.Denominator.Equals(z.Denominator) ?
                            ERational.Create(s.Numerator.Add(z.Numerator),s.Denominator) : s.Add(z);
                        if(period>0 && (i+1)%period==0) s=s.ToLowestTerms();
                    }
                    return s;
                }
                var rr=RawR();
                var er=RawE(0,true);
                static ExactRatio Read(ERational v) => ExactRatio.Create(new BigInteger(v.Numerator.ToBytes(true)),new BigInteger(v.Denominator.ToBytes(true)));
                Require(ExactRatio.Create(rr.Numerator,rr.Denominator)==q);
                foreach(int period in new[]{0,1,8}) Require(Read(RawE(period,true))==q);
                Require(Read(RawE(0,false))==q);
                Console.Error.WriteLine($"{name} raw denominator bits R={rr.Denominator.GetBitLength()} E={er.Denominator.GetUnsignedBitLengthAsInt64()} reduced={q.D.GetBitLength()}");
                Time(name,"Rationals.create",R);
                Time(name,"Rationals.accumulate",RawR);
                Time(name,"Rationals.normalize",()=>rr.CanonicalForm);
                Time(name,"ERational.create",E);
                Time(name,"ERational.accumulate",()=>RawE(0,true));
                Time(name,"ERational.plain-add",()=>RawE(0,false));
                Time(name,"ERational.normalize",er.ToLowestTerms);
                Time(name,"ERational.gcd",()=>er.Numerator.Gcd(er.Denominator));
                Time(name,"ERational.each",()=>RawE(1,true));
                Time(name,"ERational.every8",()=>RawE(8,true));
                Time(name,"ERational.export",()=>Read(er));
            }
            finally { app.CleanUp(); }
        }
    }

    static void Encode(string name,ExactRatio q)
    {
        var n=BigInteger.Abs(q.N);
        var d=q.D;
        ulong sign=q.N.Sign<0 ? 1UL<<62 : 0;
        var best=DRNumber64.FromFraction(q.N,d);
        var binary=DRNumber64.FromFraction(q.N,d,Rounding.Binary);
        var wide=DRNumber128.FromFraction(q.N,d);
        bool exact=Q(best.AsFraction())==q;
        Console.Error.WriteLine($"{name} N={n.GetBitLength()} D={d.GetBitLength()} exact64={exact} exact128={Q(wide.AsFraction())==q} best={best.Bits:X16} binary={binary.Bits:X16}");
        Time(name,"DR64.binary",()=>DRNumber64.FromFraction(q.N,d,Rounding.Binary));
        Time(name,"DR64.best",()=>DRNumber64.FromFraction(q.N,d));
        Time(name,"DR128.binary",()=>DRNumber128.FromFraction(q.N,d,Rounding.Binary));
        Time(name,"DR128.best",()=>DRNumber128.FromFraction(q.N,d));
        Time(name,"DR64.export",best.AsFraction);
        Time(name,"DR128.export",wide.AsFraction);
        Time(name,"gcd.reduced",()=>BigInteger.GreatestCommonDivisor(n,d));
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Static;
        var fallback=typeof(DRNumber64).GetMethod("EncodeReduced",flags,[typeof(BigInteger),typeof(BigInteger),typeof(ulong),typeof(bool)])!
            .CreateDelegate<Func<BigInteger,BigInteger,ulong,bool,DRNumber64>>();
        Require(fallback(n,d,sign,false)==best && fallback(n,d,sign,true)==binary);
        Time(name,"DR64.forced-fallback-best",()=>fallback(n,d,sign,false));
        Time(name,"DR64.forced-fallback-binary",()=>fallback(n,d,sign,true));
        if(exact) return;
        Require(best.Bits==Oracle.Nearest(q.N,d,new(51,1023,28,6)));
        // Isolate candidate generation. Reconstruct the same exponent range as EncodeReduced.
        var walk=typeof(DRNumber64).Assembly.GetType("DRNumber.FixedWidth")!
            .GetMethod("BoundedNeighbors",flags,[typeof(BigInteger),typeof(BigInteger),typeof(ulong)])!
            .CreateDelegate<Func<BigInteger,BigInteger,ulong,(ulong,ulong,ulong,ulong)>>();
        static int FloorLog(BigInteger a,BigInteger b)
        {
            int k=(int)(a.GetBitLength()-b.GetBitLength());
            return k-((a<<Math.Max(-k,0))<(b<<Math.Max(k,0))?1:0);
        }
        int up=51-FloorLog(n,d);
        BigInteger rem=(n<<up)%d;
        BigInteger error=BigInteger.Min(rem,d-rem);
        int first=Math.Max(-32,FloorLog((n<<up)-error,d<<up)-27);
        int last=Math.Min(31,FloorLog((n<<up)+error,d<<up)+28);
        Console.Error.WriteLine($"{name} sweep {first}..{last}");
        ulong Search()
        {
            ulong hash=0;
            for(int j=first;j<=last;j++)
            {
                var (a,b,c,e)=walk(n<<Math.Max(0,-j),d<<Math.Max(0,j),(1UL<<28)-1);
                hash=hash*31+a+b+c+e;
            }
            return hash;
        }
        Time(name,"DR64.neighbors",Search);
    }
}
