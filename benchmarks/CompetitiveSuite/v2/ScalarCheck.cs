using System.Numerics;
using DRNumber;
using PeterO.Numbers;
using Rationals;

public partial class Operators
{
    internal static void Validate()
    {
        Console.WriteLine("shape,op,method,n,exact,tol12,bytes");
        foreach (var shape in new[]{"Integer","Dyadic","Shared","Small","Repeated","Large","Decimal","Mixed"})
        foreach (var op in new[]{"Create","Add","Subtract","Multiply","Divide"})
        {
            var o = new Operators { Shape=shape, Operation=op };
            o.Setup();
            ExactRatio Source(int i) => ExactRatio.Create(o.raw[i].A,o.raw[i].B);
            var expected = Enumerable.Range(0,N).Select(i => op switch
            {
                "Create" => Source(i), "Add" => Source(i)+Source(i+N),
                "Subtract" => Source(i)-Source(i+N), "Multiply" => Source(i)*Source(i+N),
                _ => Source(i)/Source(i+N)
            }).ToArray();
            Check(o.Double, v=>CompetitiveMath.Binary(BitConverter.DoubleToUInt64Bits(v),11,52)!.Value);
            Check(o.Decimal, CompetitiveMath.DecimalValue);
            Check(o.DR64Best, v=>Ratio(v.AsFraction()),v=>v.Bits,new(51,1023,28,6));
            Check(o.DR64Binary, v=>Ratio(v.AsFraction()),v=>v.Bits,new(51,1023,28,6));
            Check(o.DR128Best, v=>Ratio(v.AsFraction()),v=>v.Bits,new(111,16383,58,10));
            Check(o.DR128Binary, v=>Ratio(v.AsFraction()),v=>v.Bits,new(111,16383,58,10));
            Check(o.RationalsRaw,v=>ExactRatio.Create(v.Numerator,v.Denominator));
            Check(o.PeterRaw,v=>ExactRatio.Create(new BigInteger(v.Numerator.ToBytes(true)),new BigInteger(v.Denominator.ToBytes(true))));

            void Check<T>(Func<T[]> run, Func<T,ExactRatio> read, Func<T,UInt128>? bits=null,Layout layout=default)
            {
                string name=run.Method.Name;
                run();
                long start=GC.GetAllocatedBytesForCurrentThread();
                for(int j=0;j<8;j++) run();
                long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
                var values=run();
                int exact=0,tol=0;
                for(int i=0;i<N;i++)
                {
                    var q=expected[i];
                    T item=values[2*N+i];
                    var value=read(item);
                    var diff=value-q;
                    if(diff.N.IsZero) exact++;
                    else if(bits!=null)
                    {
                        bool fits=layout.Field==28 ? DRNumber64.TryFromFractionExact(q.N,q.D,out _)
                            : DRNumber128.TryFromFractionExact(q.N,q.D,out _);
                        var reference=name.EndsWith("Best") ? Oracle.Nearest(q.N,q.D,layout) :
                            Oracle.NearestBinary(q.N,q.D,layout);
                        if(fits || reference!=bits(item)) throw new InvalidDataException($"{shape}/{op}/{name}/{i}");
                    }
                    else if(name.EndsWith("Raw")) throw new InvalidDataException(name);
                    if(BigInteger.Abs(diff.N)*q.D*1_000_000_000_000<=BigInteger.Max(q.D,BigInteger.Abs(q.N))*diff.D) tol++;
                }
                Console.WriteLine(FormattableString.Invariant($"{shape},{op},{name},{N},{exact},{tol},{bytes/(8.0*N)}"));
            }
        }
        static ExactRatio Ratio((BigInteger N,BigInteger D) f) => new(f.N,f.D);
    }
}
