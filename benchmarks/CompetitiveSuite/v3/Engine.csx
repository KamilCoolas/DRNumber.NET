using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using DRNumber;
using PeterO.Numbers;
using Rationals;
using A=DRNumber.DRNumber64;
using B=DRNumber.DRNumber128;

static partial class Engine
{
    static string mode="";
    static int ms, samples;
    static void Main(string[] args)
    {
        mode=args[0];
        ms=int.Parse(args[1]);
        samples=int.Parse(args[2]);
        Console.Error.WriteLine($"{Environment.Version} dynamic={RuntimeFeature.IsDynamicCodeSupported} cpu={Environment.ProcessorCount} tier={Environment.GetEnvironmentVariable("DOTNET_TieredCompilation")??"default"} pgo={Environment.GetEnvironmentVariable("DOTNET_TieredPGO")??"default"}");
        if(mode=="scalar" || mode=="basic") Scalar();
        else if(mode=="key" || mode=="batch" || mode=="profile") Batch();
        else Extra(args);
    }
    static partial void Extra(string[] args);

    [MethodImpl(MethodImplOptions.NoInlining)]
    static double Interval<T>(Func<T> run,int count,out long bytes)
    {
        T result=default!;
        var allocated=GC.GetAllocatedBytesForCurrentThread();
        long t=Stopwatch.GetTimestamp();
        for(int i=0;i<count;i++) result=run();
        double ns=Stopwatch.GetElapsedTime(t).TotalNanoseconds;
        bytes=GC.GetAllocatedBytesForCurrentThread()-allocated;
        GC.KeepAlive(result);
        return ns;
    }
    static void Time<T>(string family,string type,string op,Func<T> run,int n=1)
    {
        int count=1;
        run();
        for(int i=0;i<20;i++)
        {
            double elapsed=Interval(run,count,out _);
            if(elapsed>=ms*500000 || count>100_000_000) break;
            count*=Math.Clamp((int)(ms*1e6/Math.Max(elapsed,1)),2,16);
        }
        for(int j=0;j<(ms>=100?4:2);j++)
        {
            double elapsed=Interval(run,count,out _);
            count=(int)Math.Clamp(Math.Ceiling(count*ms*1e6/Math.Max(1,elapsed)),1,100_000_000);
        }
        for(int j=0;j<samples;j++)
        {
            double ns=Interval(run,count,out long bytes);
            Console.WriteLine($"{family},{type},{op},{j},{count},{n},{ns},{bytes}");
        }
    }

    static void Scalar()
    {
        const int n=256;
        foreach(string shape in new[]{"Integer","Shared","Small","Repeated","Large","Mixed"})
        {
            var random=new Random(20261226);
            var input=new (int a,int b)[2*n];
            for(int i=0;i<input.Length;i++)
            {
                int a=random.Next(1,shape=="Large"?1<<27:10001);
                if(random.Next(2)==1) a=-a;
                input[i]=(a,shape switch {
                    "Integer"=>1,"Shared"=>1009,"Repeated"=>new[]{7,11,23,1009}[random.Next(4)],
                    "Large"=>random.Next(1<<25,1<<27),"Mixed" when random.Next(2)==0=>1<<random.Next(1,21),
                    _=>random.Next(2,10001)});
            }
            Run("DR64Best",x=>A.FromFraction((long)x.a,x.b),[(a,b)=>a+b,(a,b)=>a-b,(a,b)=>a*b,(a,b)=>a/b]);
            Run("DR128Best",x=>B.FromFraction((long)x.a,x.b),[(a,b)=>a+b,(a,b)=>a-b,(a,b)=>a*b,(a,b)=>a/b]);
            const Rounding r=Rounding.Binary;
            Run("DR64Binary",x=>A.FromFraction((long)x.a,x.b),[(a,b)=>A.Add(a,b,r),(a,b)=>A.Subtract(a,b,r),(a,b)=>A.Multiply(a,b,r),(a,b)=>A.Divide(a,b,r)]);
            Run("DR128Binary",x=>B.FromFraction((long)x.a,x.b),[(a,b)=>B.Add(a,b,r),(a,b)=>B.Subtract(a,b,r),(a,b)=>B.Multiply(a,b,r),(a,b)=>B.Divide(a,b,r)]);
            if(mode=="basic") continue;
            Run("Double",x=>(double)x.a/x.b,[(a,b)=>a+b,(a,b)=>a-b,(a,b)=>a*b,(a,b)=>a/b]);
            Run("Decimal",x=>(decimal)x.a/x.b,[(a,b)=>a+b,(a,b)=>a-b,(a,b)=>a*b,(a,b)=>a/b]);
            Run("RationalsRaw",x=>new Rational(x.a,x.b),[(a,b)=>a+b,(a,b)=>a-b,(a,b)=>a*b,(a,b)=>a/b]);
            Run("PeterRaw",x=>ERational.Create(x.a,x.b),[(a,b)=>a.Add(b),(a,b)=>a.Subtract(b),(a,b)=>a.Multiply(b),(a,b)=>a.Divide(b)]);
            void Run<T>(string name,Func<(int a,int b),T> load,Func<T,T,T>[] ops)
            {
                T[] x=Array.ConvertAll(input,v=>load(v)),z=new T[n];
                for(int j=0;j<4;j++)
                {
                    var fn=ops[j];
                    Time(shape,name,new[]{"Add","Subtract","Multiply","Divide"}[j],()=>{
                        for(int i=0;i<n;i++)z[i]=fn(x[i],x[n+i]);
                        return z;
                    },n);
                }
            }
        }
    }
    static (long n,long d)[] Source(string shape,int count) =>
        Enumerable.Range(0,count).Select(i=>(
            shape=="changing16" ? (i%5==0?-1L:1)*(2*i+1) : i%11-5L,
            shape switch {
                "shared"=>1009L,"repeated"=>3+2*(i%7),"mixed"=>i%2==0?256:1009,
                "few"=>new[]{3,7,11}[i%3],"int-ratio"=>i%2==0?1:1009,
                "coprime"=>Primes[i%Primes.Length],_=>1009+i*6L})).ToArray();
    static readonly long[] Primes=Enumerable.Range(1009,5000).Where(x=>Enumerable.Range(2,(int)Math.Sqrt(x)-1).All(i=>x%i!=0)).Select(x=>(long)x).ToArray();
    static void Batch()
    {
        foreach(string shape in new[]{"changing16","changing64","mixed","repeated","shared","few","int-ratio","coprime"})
        {
            if(mode=="key" && shape is "few" or "int-ratio" or "coprime") continue;
            var raw=Source(shape,shape=="changing16"?16:64);
            A[] Left()=>Array.ConvertAll(raw,t=>A.FromFraction(t.n,t.d));
            B[] Right()=>Array.ConvertAll(raw,t=>B.FromFraction(t.n,t.d));
            var a=Left();var b=Right();
            var state=new ExactAccumulator();
            state.AddRange(a);
            var q=state.ToFraction();
            if(A.Sum(a)!=A.FromFraction(q.N,q.D)||B.Sum(b)!=B.FromFraction(q.N,q.D))throw new Exception(shape);
            if(mode=="key")
            {
                Time(shape,"DR64","Full",()=>A.Sum(Left()));
                Time(shape,"DR128","Full",()=>B.Sum(Right()));
                continue;
            }
            Time(shape,"DR64","Load",Left);
            Time(shape,"DR128","Load",Right);
            Time(shape,"DR64","Sum",()=>A.Sum(a));
            Time(shape,"DR128","Sum",()=>B.Sum(b));
            Time(shape,"DR64","Dot",()=>A.DotProduct(a,a));
            Time(shape,"DR128","Dot",()=>B.DotProduct(b,b));
            Time(shape,"DR64","TrySum",()=>A.TrySumExact(a,out var z)?z.Bits:0);
            Time(shape,"DR128","TrySum",()=>B.TrySumExact(b,out var z)?z.Bits:0);
            Time(shape,"DR64","TryDot",()=>A.TryDotProductExact(a,a,out var z)?z.Bits:0);
            Time(shape,"DR128","TryDot",()=>B.TryDotProductExact(b,b,out var z)?z.Bits:0);
            Time(shape,"State","ToFraction",state.ToFraction);
            Time(shape,"State","Export64",()=>state.ToDRNumber64().AsFraction());
            Time(shape,"State","Export128",()=>state.ToDRNumber128().AsFraction());
            var reusable=new ExactAccumulator();
            Time(shape,"State","Reuse",()=>{reusable.Clear();reusable.AddRange(a);return reusable;});
            Time(shape,"State","New",()=>{var s=new ExactAccumulator();s.AddRange(a);return s;});
            var half=new ExactAccumulator();
            half.AddRange(a.AsSpan(a.Length/2));
            Time(shape,"State","Merge",()=>{reusable.Clear();reusable.AddRange(a.AsSpan(0,a.Length/2));reusable.Merge(half);return reusable;});
            if(reusable.ToFraction()!=q) throw new Exception("merge");
            var moments=new ExactMoments();
            Time(shape,"Moments","Update",()=>{moments.Clear();moments.AddRange(a,a);return moments;});
            Time(shape,"Moments","Snapshot",moments.Snapshot);
            var controlled=new ControlledExactAccumulator(new(1000,65536,65536,131072,131072));
            Time(shape,"Budget","Update",()=>{controlled.Clear();return controlled.TryAddRange(a);});
            if(controlled.ToFraction()!=q)throw new Exception("controlled");
            var limited=new ControlledExactAccumulator(new(8,65536,65536,131072,131072));
            Time(shape,"Budget","Limit",()=>{limited.Clear();return limited.TryAddRange(a);});
            if(limited.Count!=8)throw new Exception("limit");
            Encode(shape,q.N,q.D);
        }
        var x=new A[32];var y=new A[32];
        for(int i=0;i<32;i++)
        {
            long k=(i%5==0?-1:1)*(2*i+1);
            x[i]=A.FromFraction(4_000_000_000L*1009+k,1009);
            y[i]=A.FromFraction(5_000_000_000L*1009+2*k-i%3,1009);
        }
        foreach(string kind in new[]{"covariance","variance"})
        {
            var v=kind=="variance"?x:y;
            var m=new ExactMoments();
            m.AddRange(x,v);
            var s=m.Snapshot();
            var (a,b)=s.SumX;var (c,d)=s.SumY;var (p,q)=s.SumXY;
            var num=32*p*b*d-a*c*q;
            var den=1024*q*b*d;
            var g=BigInteger.GreatestCommonDivisor(num,den);
            num/=g; den/=g;
            if(A.FromFraction(num,den)!=Statistics64.PopulationCovariance(x,v))throw new Exception(kind);
            if(mode=="key") Time(kind,"DR64","Encode",()=>A.FromFraction(num,den));
            else
            {
                Time(kind,"DR64","Stats",()=>kind=="variance"?Statistics64.PopulationVariance(x):Statistics64.PopulationCovariance(x,y));
                Time(kind,"Moments","Update",()=>{m.Clear();m.AddRange(x,v);return m;});
                Time(kind,"Moments","Final",()=>s.ToStatistics64());
                Encode(kind,num,den);
            }
        }
    }

    static void Encode(string shape,BigInteger n,BigInteger d)
    {
        Time(shape,"DR64","Best",()=>A.FromFraction(n,d));
        Time(shape,"DR128","Best",()=>B.FromFraction(n,d));
        Time(shape,"DR64","Binary",()=>A.FromFraction(n,d,Rounding.Binary));
        Time(shape,"DR128","Binary",()=>B.FromFraction(n,d,Rounding.Binary));
        Time(shape,"DR64","Fit",()=>A.TryFromFractionExact(n,d,out var x)?x.Bits:0);
        Time(shape,"DR128","Fit",()=>B.TryFromFractionExact(n,d,out var x)?x.Bits:0);
        if(mode!="profile")return;
        Time(shape,"BigInteger","Gcd",()=>BigInteger.GreatestCommonDivisor(n,d));
        Time(shape,"BigInteger","Multiply",()=>n*d);
        Time(shape,"BigInteger","Divide",()=>BigInteger.DivRem(d,n,out var r)+r);
        Time(shape,"BigInteger","Shift",()=>n<<112);
        ulong l=(ulong)(BigInteger.Abs(n)%100000000)+1,r0=(ulong)(d%10000000)+1;
        Time(shape,"UInt64","Divide",()=>l/r0);
        File.AppendAllText("fractions.tsv",$"{shape}\t{n}\t{d}\n");
    }
}
