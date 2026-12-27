using System.Numerics;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using DRNumber;
using PeterO.Numbers;
using Rationals;
using A=DRNumber.DRNumber64;
using B=DRNumber.DRNumber128;

static partial class Lab
{
    static int n;
    static string type="",shape="";
    static int P(int i)=>(int)((uint)(i*2654435761L)%997)-498;
    static int D(int i)=>shape=="shared"?1009:1009+6*i;
    static void Main(string[] args)
    {
        if(args[0]=="stages"){Stages(args[1]);return;}
        if(args[0]=="grid"){GridTrial();return;}
        if(args[0]=="map"){Map(args.Length>1);return;}
        shape=args[0]; n=int.Parse(args[1]); type=args[2];
        switch(type)
        {
            case "Double": Fixed(i=>(double)P(i)/D(i),Plain<double>);break;
            case "Decimal": Fixed(i=>(decimal)P(i)/D(i),Plain<decimal>);break;
            case "Scaled": Fixed(i=>(long)P(i),Scaled);break;
            case "DR64": Fixed(i=>A.FromFraction(P(i),D(i)),Dr64);break;
            case "DR128": Fixed(i=>B.FromFraction(P(i),D(i)),Dr128);break;
            case "GMP": case "binary128": Native();break;
            case "Rationals": case "ERational": case "BigInteger": Arbitrary();break;
        }
    }

    static T Measure<T>(string op,Func<T> query,long payload=0,int reuse=1)
    {
        T result=query();
        int reps=1;
        double ns;
        long bytes;
        do
        {
            bytes=GC.GetAllocatedBytesForCurrentThread();
            long start=Stopwatch.GetTimestamp();
            for(int j=0;j<reps;j++)result=query();
            ns=Stopwatch.GetElapsedTime(start).TotalNanoseconds;
            bytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
            if(ns>=2e6 || reps>=65536) break;
            reps*=Math.Clamp((int)(2e6/Math.Max(1,ns)),2,16);
        }while(true);
        Console.WriteLine($"{shape},{n},{type},{op},{reuse},{reps},{ns/reps/reuse:R},{(double)bytes/reps/reuse:R},{payload},OK");
        GC.KeepAlive(result);
        return result;
    }

    static void Sums<T>(Func<T> sum,Func<T,string> export,long payload)
    {
        var result=Measure("Sum",sum,payload);
        Console.Error.WriteLine($"value,{shape},{n},{type},{export(result)}");
        foreach(int count in new[]{10,100,1000})
        {
            if(n*count>1000000 || shape!="shared" && n*count>4096)continue;
            Measure("Sum",()=>{T z=default!;for(int i=0;i<count;i++)z=sum();return z;},payload,count);
        }
    }

    static void Fixed<T>(Func<int,T> make,Action<T[],long> reductions) where T:unmanaged,INumber<T>
    {
        long payload=(long)Unsafe.SizeOf<T>()*n;
        var a=Measure("Create",()=>{var z=new T[n];for(int i=0;i<n;i++)z[i]=make(i);return z;},payload);
        reductions(a,payload);
        if(shape!="shared")return;
        var buf=new T[n];
        Measure("Copy",()=>{a.CopyTo(buf,0);return buf;},payload);
        // Read every operand word. Shuffle indices before either timed scan.
        var order=Enumerable.Range(0,n).ToArray();
        new Random(476).Shuffle(order);
        ulong Read(bool random)
        {
            ulong h=0;
            for(int i=0;i<n;i++)
            {
                ref ulong p=ref Unsafe.As<T,ulong>(ref a[random?order[i]:i]);
                h^=p;
                if(Unsafe.SizeOf<T>()==16)h^=Unsafe.Add(ref p,1);
            }
            return h;
        }
        if(Measure("Sequential",()=>Read(false),payload)!=Measure("Random",()=>Read(true),payload))throw new Exception();
        Measure("Filter",()=>{int k=0;foreach(var x in a)if(x>T.Zero)buf[k++]=x;return k;},payload);
        var absent=T.CreateChecked(12345);
        Measure("SearchMiss",()=>Array.IndexOf(a,absent),payload);
        Measure("MinMax",()=>{T lo=a[0],hi=lo;foreach(var x in a){if(x<lo)lo=x;if(x>hi)hi=x;}return (lo,hi);},payload);
        if(n<=1000000)Measure("CopySort",()=>{a.CopyTo(buf,0);Array.Sort(buf);return buf;},payload);
        else Console.WriteLine($"{shape},{n},{type},CopySort,1,0,,,{payload},RESOURCE_LIMIT");
    }
    static void Dr64(A[] a,long payload)
    {
        foreach(var r in new[]{Rounding.Binary,Rounding.BestFraction})
        {
            type="DR64-"+r;
            Sums(()=>A.Sum(a,r),x=>x.Bits.ToString("X"),payload);
            Measure("Dot",()=>A.DotProduct(a,a,r),payload);
            if(shape=="shared"){
                Measure("Mean",()=>Statistics64.Mean(a,r),payload);
                Measure("Variance",()=>Statistics64.PopulationVariance(a,r),payload);
                Measure("CovarianceSelf",()=>Statistics64.PopulationCovariance(a,a,r),payload);
            }
            var value=A.Sum(a,r);
            Measure("Export",value.AsFraction,payload);
        }
        type="DR64";
        var s=Measure("State",()=>{var t=new ExactAccumulator();t.AddRange(a);return t;},payload);
        var q=Measure("Fraction",s.ToFraction,payload);
        Console.Error.WriteLine($"state,{shape},{n},{type},{q.N.GetBitLength()},{q.D.GetBitLength()}");
    }
    static void Dr128(B[] a,long payload)
    {
        foreach(var r in new[]{Rounding.Binary,Rounding.BestFraction})
        {
            type="DR128-"+r;
            Sums(()=>B.Sum(a,r),x=>x.Bits.ToString("X"),payload);
            Measure("Dot",()=>B.DotProduct(a,a,r),payload);
            if(shape=="shared"){
                Measure("Mean",()=>Statistics128.Mean(a,r),payload);
                Measure("Variance",()=>Statistics128.PopulationVariance(a,r),payload);
                Measure("CovarianceSelf",()=>Statistics128.PopulationCovariance(a,a,r),payload);
            }
            var value=B.Sum(a,r);
            Measure("Export",value.AsFraction,payload);
        }
        type="DR128";
        var s=Measure("State",()=>{var t=new ExactAccumulator();t.AddRange(a);return t;},payload);
        var q=Measure("Fraction",s.ToFraction,payload);
        Console.Error.WriteLine($"state,{shape},{n},{type},{q.N.GetBitLength()},{q.D.GetBitLength()}");
    }
    static void Plain<T>(T[] a,long payload) where T:INumber<T>
    {
        T Sum(){T s=T.Zero;foreach(var x in a)s+=x;return s;}
        T Moment(bool cov){
            T mean=Sum()/T.CreateChecked(n),s=T.Zero;
            T y=cov?Sum()/T.CreateChecked(n):mean;
            foreach(var x in a)s+=(x-mean)*(x-y);
            return s/T.CreateChecked(n);
        }
        Sums(Sum,x=>x.ToString()!,payload);
        Measure("Dot",()=>{T s=T.Zero;foreach(var x in a)s+=x*x;return s;},payload);
        Measure("Mean",()=>Sum()/T.CreateChecked(n),payload);
        Measure("Variance",()=>Moment(false),payload);
        Measure("CovarianceSelf",()=>Moment(true),payload);
    }
    static void Scaled(long[] a,long payload)
    {
        long Sum(){long s=0;foreach(long x in a)s=checked(s+x);return s;}
        long Dot(){long s=0;foreach(long x in a)s=checked(s+x*x);return s;}
        (Int128,Int128) Moment(bool cov){
            checked{
                Int128 s=Sum(),t=cov?Sum():s;
                return ((Int128)n*Dot()-s*t,(Int128)1009*1009*n*n);
            }
        }
        Sums(Sum,x=>x+"/1009",payload);
        Measure("Mean",()=>(Sum(),1009L*n),payload);
        Measure("Dot",()=>(Dot(),1009*1009),payload);
        Measure("Variance",()=>Moment(false),payload);
        Measure("CovarianceSelf",()=>Moment(true),payload);
    }
    static void Arbitrary()
    {
        if(type=="Rationals")
        {
            var a=Measure("Create",()=>Enumerable.Range(0,n).Select(i=>new Rational(P(i),D(i))).ToArray());
            Rational Sum(){
                Rational s=Rational.Zero;
                for(int i=0;i<n;i++){
                    var x=a[i];
                    s=s.Denominator==x.Denominator?new Rational(s.Numerator+x.Numerator,x.Denominator):s+x;
                    if(shape!="shared" && i%8==7)s=s.CanonicalForm;
                }
                return s.CanonicalForm;
            }
            Sums(Sum,x=>x.Numerator+"/"+x.Denominator,n*Unsafe.SizeOf<Rational>());
        }
        else if(type=="ERational")
        {
            var a=Measure("Create",()=>Enumerable.Range(0,n).Select(i=>ERational.Create(P(i),D(i))).ToArray());
            ERational Sum(){
                var s=a[0];
                for(int i=1;i<n;i++){
                    var x=a[i];
                    s=s.Denominator.Equals(x.Denominator)?ERational.Create(s.Numerator.Add(x.Numerator),x.Denominator):s.Add(x);
                    if(shape!="shared" && i%8==7)s=s.ToLowestTerms();
                }
                return s.ToLowestTerms();
            }
            Sums(Sum,x=>x.Numerator+"/"+x.Denominator,n*IntPtr.Size);
        }
        else
        {
            var a=Measure("Create",()=>Enumerable.Range(0,n).Select(i=>((BigInteger)P(i),(BigInteger)D(i))).ToArray());
            (BigInteger,BigInteger) Sum(){
                var (p,q)=a[0];
                foreach(var (x,y) in a.AsSpan(1)){
                    if(q==y){p+=x;continue;}
                    var g=BigInteger.GreatestCommonDivisor(q,y);
                    p=p*(y/g)+x*(q/g);q*=y/g;
                }
                var f=BigInteger.GreatestCommonDivisor(p,q);
                return (p/f,q/f);
            }
            Sums(Sum,x=>x.Item1+"/"+x.Item2,n*Unsafe.SizeOf<(BigInteger,BigInteger)>());
        }
    }
    [StructLayout(LayoutKind.Sequential)] record struct Input(long P,long Q,long E);
    [StructLayout(LayoutKind.Sequential)] record struct Word(ulong Low,ulong High);
    [StructLayout(LayoutKind.Sequential)] record struct Memory(ulong Gross,ulong Live,ulong Peak);
    const string Lib="drn_competitive";
    [DllImport(Lib)] static extern void drn_native_init();
    [DllImport(Lib)] static extern IntPtr drn_prepare(Input[] x,IntPtr y,int n,int op,int quad);
    [DllImport(Lib)] static extern void drn_release(IntPtr s);
    [DllImport(Lib)] static extern Word drn_run(IntPtr s);
    [DllImport(Lib)] static extern int drn_sum_retained(IntPtr s);
    [DllImport(Lib)] static extern int drn_sum_export(IntPtr s,[Out]byte[] num,[Out]byte[] den,nuint cap,out nuint a,out nuint b,out int sign);
    [DllImport(Lib)] static extern void drn_measure_start();
    [DllImport(Lib)] static extern void drn_measure_stop(out Memory m);
    static void Native()
    {
        drn_native_init();
        var input=Enumerable.Range(0,n).Select(i=>new Input(P(i),D(i),0)).ToArray();
        IntPtr Create()=>drn_prepare(input,IntPtr.Zero,n,4,type=="GMP"?0:1);
        Measure("CreateFree",()=>{drn_release(Create());return true;});
        drn_measure_start();
        var state=Create();
        drn_measure_stop(out var setup);
        int payload=drn_sum_retained(state);
        var a=new byte[32768];var b=new byte[32768];
        (BigInteger,BigInteger) Sum(){
            if(drn_sum_export(state,a,b,(nuint)a.Length,out var al,out var bl,out int sign)==0)throw new Exception("capacity");
            return (sign*new BigInteger(a.AsSpan(0,(int)al),true),new BigInteger(b.AsSpan(0,(int)bl),true));
        }
        if(type=="GMP")Sums(Sum,x=>x.Item1+"/"+x.Item2,payload);
        else Sums(()=>drn_run(state),x=>$"{x.High:X16}{x.Low:X16}",payload);
        drn_measure_start();
        if(type=="GMP")Sum();else drn_run(state);
        drn_measure_stop(out var query);
        Console.Error.WriteLine($"native,{shape},{n},{type},{setup.Gross},{setup.Peak},{query.Gross},{query.Peak}");
        drn_release(state);
    }
}
