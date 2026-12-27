using System.Numerics;
using System.Reflection;
using DRNumber;
using PeterO.Numbers;
using Rationals;
using Pair=(ulong p,ulong q,ulong r,ulong s);

static partial class Lab
{
    // Probes are independent. Timing the pieces also pays delegate and call
    // overhead, and forced probes can exercise work skipped by production.
    static void Stages(string file)
    {
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Static;
        var fw=typeof(DRNumber64).Assembly.GetType("DRNumber.FixedWidth")!;
        var exact=fw.GetMethod("BoundedNeighbors",flags,[typeof(BigInteger),typeof(BigInteger),typeof(ulong)])!
            .CreateDelegate<Func<BigInteger,BigInteger,ulong,Pair>>();
        var fixedWalk=fw.GetMethods(flags).Single(x=>x.Name=="BoundedNeighbors" && x.GetParameters().Length==7)
            .CreateDelegate<Func<UInt128,UInt128,ulong,ulong,ulong,ulong,ulong,Pair>>();
        foreach(var line in File.ReadLines(file)){
            var parts=line.Split('\t');
            shape=parts[0];
            n=shape=="changing16"?16:shape.EndsWith("variance")?32:64;
            BigInteger a=BigInteger.Abs(BigInteger.Parse(parts[1])),b=BigInteger.Parse(parts[2]);
            foreach(int m in new[]{28,58}){
                type=m==28?"DR64":"DR128";
                int min=m==28?-32:-512;
                ulong limit=(1UL<<m)-1;
                int Top(){
                    int e=(int)(a.GetBitLength()-b.GetBitLength());
                    return e-((a<<Math.Max(0,-e))<(b<<Math.Max(0,e))?1:0);
                }
                int log=Measure("Top",Top);
                Measure("GridRange",()=>(Math.Max(min,Top()),Math.Min(-min-1,Top()+1)));
                int up=(m==28?51:111)-log;
                BigInteger unit=BigInteger.One<<Math.Max(0,up);
                BigInteger divisor=b<<Math.Max(0,-up);
                BigInteger rem=(a*unit)%divisor;
                BigInteger error=BigInteger.Min(rem,divisor-rem);
                BigInteger x=a<<Math.Max(0,-log),y=b<<Math.Max(0,log);
                int trim=Math.Max(0,(int)Math.Max(x.GetBitLength(),y.GetBitLength())-(m==28?64:128));
                var (p,q,r,s)=Measure("OneFullWalk",()=>exact(x,y,limit));
                Measure("OneHeadWalk",()=>fixedWalk((UInt128)(x>>trim),(UInt128)(y>>trim),limit,0,1,1,0));
                var residual=Measure("Residual",()=>BigInteger.Abs(x*q-y*p));
                var den=(BigInteger)q<<Math.Max(0,-log);
                Measure("Compare",()=>(residual*unit).CompareTo(error*den));
                int First(ulong num,ulong d){
                    int j=BitOperations.TrailingZeroCount(num);
                    return Math.Max(min,log+j-BitOperations.TrailingZeroCount(d)-(m-1-BitOperations.Log2(num>>j)));
                }
                if(s!=0 && r!=0)Measure("ForcedTie",()=>First(p,q)==First(r,s)?((UInt128)p*s).CompareTo((UInt128)r*q):First(p,q).CompareTo(First(r,s)));
                Measure("RepackFields",()=>{
                    int e=First(p,q),tn=BitOperations.TrailingZeroCount(p),td=BitOperations.TrailingZeroCount(q);
                    int shift=log+tn-td-e;
                    return (e,(p>>tn)<<Math.Max(0,shift),(q>>td)<<Math.Max(0,-shift));
                });
                Measure("Promote128",()=>((BigInteger)(UInt128.MaxValue-q))<<Math.Max(1,log));
            }
        }
        shape="mixed";n=64;
        var pairs=Enumerable.Range(0,n).Select(i=>(i%11-5,i%2==0?256:1009)).ToArray();
        var terms=Array.ConvertAll(pairs,t=>new Rational(t.Item1,t.Item2));
        var eTerms=Array.ConvertAll(pairs,t=>ERational.Create(t.Item1,t.Item2));
        type="Rationals";
        var value=Measure("Plain",()=>{var x=Rational.Zero;foreach(var t in terms)x+=t;return x;});
        Measure("CanonicalFields",()=>{var v=value.CanonicalForm;return (v.Numerator,v.Denominator);});
        Measure("RawFields",()=>(value.Numerator,value.Denominator));
        type="ERational";
        var er=Measure("Plain",()=>{var x=ERational.Zero;foreach(var t in eTerms)x=x.Add(t);return x;});
        var norm=Measure("Lowest",er.ToLowestTerms);
        Measure("RawFields",()=>(er.Numerator,er.Denominator));
        Measure("RawBytes",()=>(er.Numerator.ToBytes(true),er.Denominator.ToBytes(true)));
        Measure("CanonicalBytes",()=>(norm.Numerator.ToBytes(true),norm.Denominator.ToBytes(true)));
        if(norm.Numerator.ToInt32Checked()!=-1329 || norm.Denominator.ToInt32Checked()!=64576)throw new Exception();
    }
}
