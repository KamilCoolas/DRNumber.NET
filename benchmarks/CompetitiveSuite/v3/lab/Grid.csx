using DRNumber;
using A=DRNumber.DRNumber64;
using B=DRNumber.DRNumber128;

static partial class Lab
{
    static void GridTrial()
    {
        foreach(string profile in new[]{"common-even","large-dyadic","large-shift","stride"})
        {
            shape=profile;
            n=4096;
            (long,long) Source(int i)=>profile switch{
                "common-even"=>(P(i),1009),
                "large-dyadic"=>((long)(i%11+1)<<48,1),
                "large-shift"=>((long)(i%11+1)<<48,1009),
                _=>((long)(i%11+1)<<8,1009)
            };
            var raw=Enumerable.Range(0,n).Select(Source).ToArray();
            var a=Array.ConvertAll(raw,t=>A.FromFraction(t.Item1,t.Item2));
            var b=Array.ConvertAll(raw,t=>B.FromFraction(t.Item1,t.Item2));
            type="DR64";
            var x=Measure("Sum",()=>A.Sum(a));
            type="DR128";
            var y=Measure("Sum",()=>B.Sum(b));
            Console.Error.WriteLine($"{shape},{x.Bits:X},{y.Bits:X}");
        }
    }
}
