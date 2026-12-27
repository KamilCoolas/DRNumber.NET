using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using DRNumber;
using PeterO.Numbers;

internal static partial class PhasePanel
{
    const int Size=256;
    static readonly int[] P=Enumerable.Range(0,Size).Select(i=>(i*137)%509-254).ToArray();
    static readonly int[] D=Enumerable.Range(0,Size).Select(i=>1<<(i%4)).ToArray();
    static readonly string[] Names=["Add","Subtract","Multiply","Divide"];
    [DllImport("vectors")] static extern void init_vectors(int[] p,int[] d);
    [DllImport("vectors")] static extern void run_vectors(int type,int op);
    [DllImport("vectors")] static extern int check_vectors(int type,double[] expected);
    [DllImport("vectors")] static extern void free_vectors();

    internal static void Extended()
    {
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        Options<DRNumber64>("DR64",x=>x.ToDouble(),x=>x.ToDecimal(),x=>x.ToInt64(),x=>(Int128)x,
            (x,b)=>x.TryWriteBytes(b),b=>DRNumber64.FromBytes(b),8);
        Options<DRNumber128>("DR128",x=>x.ToDouble(),x=>x.ToDecimal(),x=>x.ToInt64(),x=>(Int128)x,
            (x,b)=>x.TryWriteBytes(b),b=>DRNumber128.FromBytes(b),16);
        Generic<DRNumber64>("DR64");
        Generic<DRNumber128>("DR128");
        Generic<float>("float");
        Generic<double>("double");
        Generic<decimal>("decimal");
        init_vectors(P,D);
        try
        {
            for(int op=0;op<4;op++)
            {
                var expected=Indices(i=>Expected(op,i));
                for(int t=0;t<3;t++)
                {
                    int Batch() { run_vectors(t,op); return t; }
                    Batch();
                    Require(check_vectors(t,expected)==1);
                    Time("grid-"+Names[op],new[]{"GMP","MPFR113","binary128"}[t],Batch,Size);
                }
            }
        }
        finally { free_vectors(); }
        var fq=EContext.Binary128;
        var dq=EContext.Decimal128;
        Foreign("EFloat128",x=>EFloat.FromDouble(x),x=>x.ToDouble(),
            [(a,b)=>a.Add(b,fq),(a,b)=>a.Subtract(b,fq),(a,b)=>a.Multiply(b,fq),(a,b)=>a.Divide(b,fq)]);
        Foreign("EDecimal128",x=>EDecimal.FromDouble(x),x=>x.ToDouble(),
            [(a,b)=>a.Add(b,dq),(a,b)=>a.Subtract(b,dq),(a,b)=>a.Multiply(b,dq),(a,b)=>a.Divide(b,dq)]);
        Foreign("BigInteger",x=>ExactRatio.Create((int)(x*256),256),x=>(double)x.N/(double)x.D,
            [(a,b)=>a+b,(a,b)=>a-b,(a,b)=>a*b,(a,b)=>a/b]);
    }

    static T[] Indices<T>(Func<int,T> get) => Enumerable.Range(0,Size).Select(get).ToArray();
    static double Expected(int op,int i)
    {
        double a=P[i]/256d,b=D[i];
        return op switch { 0=>a+b,1=>a-b,2=>a*b,_=>a/b };
    }

    static void Foreign<T>(string name,Func<double,T> create,Func<T,double> read,Func<T,T,T>[] ops)
    {
        var a=Indices(i=>create(P[i]/256d));
        var b=Indices(i=>create(D[i]));
        T[] output=new T[Size];
        for(int op=0;op<4;op++)
        {
            var apply=ops[op];
            T[] Batch()
            {
                for(int i=0;i<Size;i++) output[i]=apply(a[i],b[i]);
                return output;
            }
            Batch();
            for(int i=0;i<Size;i++) Require(read(output[i])==Expected(op,i));
            Time("grid-"+Names[op],name,Batch,Size);
        }
    }

    static void Generic<T>(string name) where T:INumber<T>
    {
        T[] a=Indices(i=>T.CreateChecked(P[i]/256d)),b=Indices(i=>T.CreateChecked(D[i])),output=new T[Size];
        for(int op=0;op<4;op++)
        {
            T[] Batch()
            {
                switch(op)
                {
                    case 0: for(int i=0;i<Size;i++) output[i]=a[i]+b[i]; break;
                    case 1: for(int i=0;i<Size;i++) output[i]=a[i]-b[i]; break;
                    case 2: for(int i=0;i<Size;i++) output[i]=a[i]*b[i]; break;
                    default: for(int i=0;i<Size;i++) output[i]=a[i]/b[i]; break;
                }
                return output;
            }
            Batch();
            for(int i=0;i<Size;i++) Require(output[i]==T.CreateChecked(Expected(op,i)));
            Time("grid-"+Names[op],name,Batch,Size);
        }
        // Every intermediate is an exact dyadic for every participating type.
        // Add/subtract visit a permuted grid. Multiply/divide use adjacent power-of-two ratios.
        for(int op=0;op<4;op++)
        {
            var state=Indices(i=>op<2 ? T.CreateChecked(P[i]/256d) : T.CreateChecked(1<<((i*5)%9)));
            var step=Indices(i=>{
                var x=state[i];
                var y=state[(i+1)%Size];
                return op switch {0=>y-x,1=>x-y,2=>y/x,_=>x/y};
            });
            T Chain()
            {
                T z=state[0];
                switch(op)
                {
                    case 0: for(int i=0;i<Size;i++) output[i]=z+=step[i]; break;
                    case 1: for(int i=0;i<Size;i++) output[i]=z-=step[i]; break;
                    case 2: for(int i=0;i<Size;i++) output[i]=z*=step[i]; break;
                    default: for(int i=0;i<Size;i++) output[i]=z/=step[i]; break;
                }
                return z;
            }
            Require(Chain()==state[0]);
            for(int i=0;i<Size;i++) Require(output[i]==state[(i+1)%Size]);
            Time("chain-"+Names[op],name,Chain,Size);
        }
    }

    static void Options<T>(string name, Func<T,double> toDouble,Func<T,decimal> toDecimal,Func<T,long> toLong,
        Func<T,Int128> toWide,Func<T,byte[],bool> write, Func<byte[],T> read,int size)
        where T:struct,INumber<T>,IUtf8SpanParsable<T>,IUtf8SpanFormattable
    {
        var culture=CultureInfo.InvariantCulture;
        var a=Indices(i=>T.CreateChecked(P[i]/256d));
        var b=Indices(i=>i%4==0 ? a[i] : T.CreateChecked(P[(i+1)%Size]/256d));
        var text=Indices(i=>a[i].ToString("G",culture));
        var utf=Indices(i=>Encoding.UTF8.GetBytes(text[i]));
        var json=Indices(i=>JsonSerializer.SerializeToUtf8Bytes(a[i]));
        var dest=Indices(i=>new byte[64]);
        var bytes=Indices(i=>new byte[size]);
        var longs=Indices(i=>(long)P[i]*1_000_003);
        var wide=Indices(i=>(Int128)longs[i]<<66);
        var doubles=Indices(i=>P[i]/256d);
        var decimals=Indices(i=>P[i]/256m);
        void Map<U>(string method,Func<int,U> apply,Func<int,U,bool> valid)
        {
            U[] result=new U[Size];
            U[] Batch()
            {
                for(int i=0;i<Size;i++) result[i]=apply(i);
                return result;
            }
            Batch();
            for(int i=0;i<Size;i++) Require(valid(i,result[i]));
            Time("api-"+method,name,Batch,Size);
        }
        Map("identity",i=>a[i],(i,x)=>x==a[i]);
        Map("less",i=>a[i]<b[i],(i,x)=>x==(i%4!=0 && P[i]<P[(i+1)%Size]));
        Map("equal",i=>a[i]==b[i],(i,x)=>x==(i%4==0));
        Map("CompareTo",i=>a[i].CompareTo(b[i]),(i,x)=>Math.Sign(x)==(i%4==0?0:P[i].CompareTo(P[(i+1)%Size])));
        var divisor=T.CreateChecked(0.125);
        Map("remainder",i=>a[i]%divisor,(i,x)=>toDouble(x)==doubles[i]%0.125);
        Map("fromInt64",i=>T.CreateChecked(longs[i]),(i,x)=>toLong(x)==longs[i]);
        Map("fromInt128",i=>T.CreateChecked(wide[i]),(i,x)=>toWide(x)==wide[i]);
        Map("fromDouble",i=>T.CreateChecked(doubles[i]),(i,x)=>x==a[i]);
        Map("fromDecimal",i=>T.CreateChecked(decimals[i]),(i,x)=>x==a[i]);
        Map("toDouble",i=>toDouble(a[i]),(i,x)=>x==doubles[i]);
        Map("toDecimal",i=>toDecimal(a[i]),(i,x)=>x==decimals[i]);
        Map("toInt64",i=>toLong(a[i]),(i,x)=>x==(long)doubles[i]);
        Map("toInt128",i=>toWide(a[i]),(i,x)=>x==(Int128)doubles[i]);
        Map("parse",i=>T.Parse(text[i],culture),(i,x)=>x==a[i]);
        Map("format",i=>a[i].ToString("G",culture),(i,x)=>x==text[i]);
        Map("utf8Parse",i=>T.Parse(utf[i],culture),(i,x)=>x==a[i]);
        Map("utf8Format",i=>a[i].TryFormat(dest[i],out int count,"G",culture)?count:-1,
            (i,x)=>x>=0 && dest[i].AsSpan(0,x).SequenceEqual(utf[i]));
        Map("jsonWrite",i=>JsonSerializer.SerializeToUtf8Bytes(a[i]),(i,x)=>x.SequenceEqual(json[i]));
        Map("jsonRead",i=>JsonSerializer.Deserialize<T>(json[i]),(i,x)=>x==a[i]);
        Map("binaryWrite",i=>write(a[i],bytes[i]),(i,x)=>x && read(bytes[i])==a[i]);
        Map("binaryRead",i=>read(bytes[i]),(i,x)=>x==a[i]);
    }
}
