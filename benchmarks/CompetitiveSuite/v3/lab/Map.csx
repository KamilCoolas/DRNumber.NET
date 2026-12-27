using System.Numerics;
using System.Diagnostics;
using DRNumber;
using A=DRNumber.DRNumber64;
using B=DRNumber.DRNumber128;
using Q=(System.Numerics.BigInteger p,System.Numerics.BigInteger q);

static partial class Lab
{
    static Q Total(Q[] items){
        BigInteger a=0,b=1;
        foreach(var (p,q) in items){
            a=a*q+b*p;b*=q;
            var g=BigInteger.GreatestCommonDivisor(a,b);
            a/=g;b/=g;
        }
        return(a,b);
    }

    static void Map(bool trace)
    {
        int id=0;
        foreach(int nb in new[]{10,27,40,55,64})
        foreach(int db in new[]{10,27,40,55,64})
        foreach(int e in new[]{-100,0,100})
        foreach(int gap in new[]{0,24,200})
            Cell("fields",nb,db,e,gap,16,4,0);
        foreach(int size in new[]{2,16,64,256})
        foreach(int distinct in new[]{1,2,8,32})
        foreach(int mix in new[]{0,25,50,75,100})
            if(distinct<=size) Cell("blend",17,17,0,5,size,distinct,mix);
        foreach(int e in new[]{-16498,-16493,-1076,-1073,-1023,-540,-512,-59,-32,-1,31,511,567,900})
            Cell("boundary",7,7,e,0,1,1,0);

        void Cell(string group,int nb,int db,int exp,int gap,int count,int distinct,int mix)
        {
            id++;
            Q[] raw=Enumerable.Range(0,count).Select(i=>{
                BigInteger p=(BigInteger.One<<(nb-1))+(2*i+1)% (BigInteger.One<<(nb-1));
                BigInteger d=i*100<count*mix?BigInteger.One:(BigInteger.One<<(db-1))+3+2*(i%distinct);
                int shift=exp-(i%2)*gap;
                return Oracle.Scale(i%3==1?-p:p,d,shift);
            }).ToArray();
            var source=Total(raw);
            foreach(var r in new[]{Rounding.Binary,Rounding.BestFraction})
            {
                Test(64,x=>A.FromFraction(x.p,x.q,r),(A[] a)=>A.Sum(a,r),x=>x.AsFraction(),x=>x.Bits);
                Test(128,x=>B.FromFraction(x.p,x.q,r),(B[] a)=>B.Sum(a,r),x=>x.AsFraction(),x=>x.Bits);

                void Test<T>(int width,Func<Q,T> load,Func<T[],T> sum,Func<T,Q> read,Func<T,UInt128> word)
                {
                    T[] Load()=>Array.ConvertAll(raw,x=>load(x));
                    if(trace){
                        Console.Error.WriteLine($"@{id},{width},{r},load");
                        AppContext.SetSwitch("DRNumber.ResearchTrace",true);
                        var arr=Load();
                        Console.Error.WriteLine($"@{id},{width},{r},sum");
                        sum(arr);
                        AppContext.SetSwitch("DRNumber.ResearchTrace",false);
                        return;
                    }
                    var a=Load();
                    var actual=Array.ConvertAll(a,x=>read(x));
                    int fit=actual.Where((x,i)=>x.p*raw[i].q==raw[i].p*x.q).Count();
                    int binary=a.Count(x=>(word(x)>>(width-1))==0);
                    var stored=Total(actual);
                    var z=sum(a);
                    var val=read(z);
                    Layout f=width==64?new(51,1023,28,6):new(111,16383,58,10);
                    if(r==Rounding.BestFraction && val!=stored && word(z)!=Oracle.Nearest(stored.p,stored.q,f))
                        throw new Exception($"oracle {id} {width}");
                    var (ns,bytes)=Time(()=>sum(a));
                    var (full,alloc)=Time(()=>sum(Load()));
                    string Error(Q q){
                        var diff=BigInteger.Abs(val.p*q.q-val.q*q.p);
                        return $"{diff:X},{val.q*q.q:X},{val.q*BigInteger.Abs(q.p):X}";
                    }
                    Console.WriteLine($"{id},{group},{nb},{db},{exp},{gap},{count},{distinct},{mix},{width},{r},{fit},{binary},{word(z):X},{val.p.IsZero && !source.p.IsZero},{Error(source)},{Error(stored)},{ns:R},{bytes:R},{full:R},{alloc:R}");
                }
            }
        }
        static (double,double) Time<T>(Func<T> query){
            T x=query();
            for(int k=1;;k*=2){
                long begin=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                for(int j=0;j<k;j++)x=query();
                double t=Stopwatch.GetElapsedTime(start).TotalNanoseconds;
                long bytes=GC.GetAllocatedBytesForCurrentThread()-begin;
                GC.KeepAlive(x);
                if(t>1200000)return (t/k,(double)bytes/k);
            }
        }
    }
}
