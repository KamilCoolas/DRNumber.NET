using System.Globalization;
using System.Numerics;
using DRNumber;

internal static class StreamAudit
{
    // One row per pair. Only raw words and status codes leave this process.
    internal static void Run()
    {
        static BigInteger Hex(string s) => s[0] == '-' ? -Hex(s[1..]) :
            BigInteger.Parse("0" + s, NumberStyles.HexNumber);
        while (Console.ReadLine() is { } line)
        {
            var fields = line.Split(' ');
            var (a,b,c,d) = (Hex(fields[0]),Hex(fields[1]),Hex(fields[2]),Hex(fields[3]));
            bool sample = fields[4] == "1";
            var row = new List<string>();
            Check<DRNumber64>(new(51,1023,28,6), DRNumber64.FromFraction,
                [DRNumber64.Add, DRNumber64.Subtract, DRNumber64.Multiply, DRNumber64.Divide],
                x => x.Bits, x => x.AsFraction(), DRNumber64.TryFromFractionExact);
            Check<DRNumber128>(new(111,16383,58,10), DRNumber128.FromFraction,
                [DRNumber128.Add, DRNumber128.Subtract, DRNumber128.Multiply, DRNumber128.Divide],
                x => x.Bits, x => x.AsFraction(), DRNumber128.TryFromFractionExact);
            Console.WriteLine(string.Join(' ',row));

            void Check<T>(Layout layout, Func<BigInteger,BigInteger,Rounding,T> create,
                Func<T,T,Rounding,T>[] ops, Func<T,UInt128> bits,
                Func<T,(BigInteger N,BigInteger D)> decode, TryExact<T> exact)
            {
                row.Add(exact(a,b,out var left) ? bits(left).ToString("x") : "-");
                row.Add(exact(c,d,out var right) ? bits(right).ToString("x") : "-");
                foreach (var policy in new[]{Rounding.Binary,Rounding.BestFraction})
                {
                    bool oracle = sample && policy == Rounding.BestFraction;
                    bool Emit(Func<T> get, string overflow, out T value, BigInteger n, BigInteger den)
                    {
                        try { value = get(); }
                        catch (OverflowException) { row.Add(overflow); value = default!; return false; }
                        catch (DivideByZeroException) { row.Add("Z"); value = default!; return false; }
                        string word = bits(value).ToString("x");
                        if (oracle)
                        {
                            if (den.Sign < 0) (n,den) = (-n,-den);
                            word += "/" + Oracle.Nearest(n,den,layout).ToString("x");
                        }
                        row.Add(word);
                        return true;
                    }
                    bool l = Emit(()=>create(a,b,policy),"I",out T x,a,b);
                    bool r = Emit(()=>create(c,d,policy),"I",out T y,c,d);
                    if (!l || !r) { row.AddRange(["I","I","I","I"]); continue; }
                    var (p,q) = oracle ? decode(x) : (0,1);
                    var (s,t) = oracle ? decode(y) : (0,1);
                    for (int i=0;i<4;i++)
                    {
                        var (n,den) = i switch {
                            0 => (p*t+s*q,q*t), 1 => (p*t-s*q,q*t),
                            2 => (p*s,q*t), _ => (p*t,q*s)
                        };
                        Emit(()=>ops[i](x,y,policy),"O",out _,n,den);
                    }
                }
            }
        }
    }

    private delegate bool TryExact<T>(BigInteger n, BigInteger d, out T value);
}
