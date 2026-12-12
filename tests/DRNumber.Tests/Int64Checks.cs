using System.Numerics;
using DRNumber;

static class Int64Checks
{
    internal static void Run()
    {
        long[] edges=[long.MinValue,long.MinValue+1,-(1L<<58),-1,0,1,3,
            (1L<<28)-1,1L<<28,(1L<<58)-1,1L<<58,long.MaxValue-1,long.MaxValue];
        int cases=0;
        foreach(long n in edges)
        foreach(long d in edges)
        {
            if(d==0) continue;
            Check(n,d);
            cases++;
        }
        var random=new Random(11011);
        for(int i=0;i<20_000;i++)
        {
            long n=random.NextInt64(long.MinValue,long.MaxValue);
            long d=random.NextInt64(long.MinValue,long.MaxValue);
            if(d==0) continue;
            Check(n,d);
            cases++;
        }
        ZeroDenominator(()=>DRNumber64.TryFromFractionExact(0L,0L,out _));
        ZeroDenominator(()=>DRNumber128.TryFromFractionExact(0L,0L,out _));
        ZeroDenominator(()=>DRNumber64.FromFraction(0L,0L));
        ZeroDenominator(()=>DRNumber128.FromFraction(0L,0L));
        Console.WriteLine($"PASS Int64 ingress: {cases:N0} operand pairs on both widths, both policies, exact status and edges");
    }

    static void Check(long n,long d)
    {
        var big=(BigInteger)n;
        if(DRNumber64.FromFraction(n,d).Bits!=DRNumber64.FromFraction(big,d).Bits ||
           DRNumber128.FromFraction(n,d).Bits!=DRNumber128.FromFraction(big,d).Bits ||
           DRNumber64.FromFraction(n,d,Rounding.Binary).Bits!=DRNumber64.FromFraction(big,d,Rounding.Binary).Bits ||
           DRNumber128.FromFraction(n,d,Rounding.Binary).Bits!=DRNumber128.FromFraction(big,d,Rounding.Binary).Bits)
            throw new InvalidOperationException($"Int64 conversion differs at {n}/{d}");
        var exact64=DRNumber64.TryFromFractionExact(n,d,out var a);
        var exact128=DRNumber128.TryFromFractionExact(n,d,out var b);
        if(exact64!=DRNumber64.TryFromFractionExact(big,d,out var c) || a.Bits!=c.Bits ||
           exact128!=DRNumber128.TryFromFractionExact(big,d,out var e) || b.Bits!=e.Bits)
            throw new InvalidOperationException($"Int64 exact conversion differs at {n}/{d}");
        if(exact64) Match(n,d,a.AsFraction());
        if(exact128) Match(n,d,b.AsFraction());
    }

    static void Match(long n,long d,(BigInteger N,BigInteger D) result)
    {
        if(result.N*d!=result.D*n) throw new InvalidOperationException("Inexact ratio accepted");
    }

    static void ZeroDenominator(Action action)
    {
        try { action(); }
        catch(DivideByZeroException) { return; }
        throw new InvalidOperationException("Division by zero accepted");
    }
}
