using System.Numerics;
using DRNumber;

delegate bool TryOp<T>(T x, T y, out T result);

sealed record Ops<T>(string Name, Layout F,
    Func<BigInteger,BigInteger,T> Make, Func<T,UInt128> Bits, Func<UInt128,T> Raw,
    Func<T,(BigInteger N,BigInteger D)> Fraction,
    Func<T,T,T>[] Plain, Func<T,T,Rounding,T>[] WithRounding, TryOp<T>[] Try, Func<T,T,T>[] Checked,
    Func<BigInteger,BigInteger,(bool Ok,T Value)> FromExact,
    Action<ExactAccumulator,T> Accumulate, Action<ExactAccumulator,T> Deduct,
    Action<ExactAccumulator,T,T> AccumulateProduct, Func<ExactAccumulator,Rounding,T> Finish,
    Func<ExactAccumulator,T> FinishDefault)
    where T:struct,IComparable<T>,IEquatable<T>;

static class ExtraChecks
{
    static void Check(bool pass, string name)
    {
        if (!pass) throw new InvalidOperationException(name);
    }

    public static void Run()
    {
        Run(new Ops<DRNumber64>("DRNumber64", new Layout(51,1023,28,6),
            DRNumber64.FromFraction, x => x.Bits, x => DRNumber64.FromBits((ulong)x), x => x.AsFraction(),
            new Func<DRNumber64,DRNumber64,DRNumber64>[]{ (a,b)=>a+b,(a,b)=>a-b,(a,b)=>a*b,(a,b)=>a/b },
            new Func<DRNumber64,DRNumber64,Rounding,DRNumber64>[]{ DRNumber64.Add,DRNumber64.Subtract,DRNumber64.Multiply,DRNumber64.Divide },
            new TryOp<DRNumber64>[]{ DRNumber64.TryAddExact,DRNumber64.TrySubtractExact,DRNumber64.TryMultiplyExact,DRNumber64.TryDivideExact },
            new Func<DRNumber64,DRNumber64,DRNumber64>[]{ DRNumber64.AddExact,DRNumber64.SubtractExact,DRNumber64.MultiplyExact,DRNumber64.DivideExact },
            (n,d) => (DRNumber64.TryFromFractionExact(n,d,out var v), v),
            (acc,x) => acc.Add(x), (acc,x) => acc.Subtract(x), (acc,x,y) => acc.AddProduct(x,y),
            (acc,r) => acc.ToDRNumber64(r), acc => acc.ToDRNumber64()));
        Run(new Ops<DRNumber128>("DRNumber128", new Layout(111,16383,58,10),
            DRNumber128.FromFraction, x => x.Bits, DRNumber128.FromBits, x => x.AsFraction(),
            new Func<DRNumber128,DRNumber128,DRNumber128>[]{ (a,b)=>a+b,(a,b)=>a-b,(a,b)=>a*b,(a,b)=>a/b },
            new Func<DRNumber128,DRNumber128,Rounding,DRNumber128>[]{ DRNumber128.Add,DRNumber128.Subtract,DRNumber128.Multiply,DRNumber128.Divide },
            new TryOp<DRNumber128>[]{ DRNumber128.TryAddExact,DRNumber128.TrySubtractExact,DRNumber128.TryMultiplyExact,DRNumber128.TryDivideExact },
            new Func<DRNumber128,DRNumber128,DRNumber128>[]{ DRNumber128.AddExact,DRNumber128.SubtractExact,DRNumber128.MultiplyExact,DRNumber128.DivideExact },
            (n,d) => (DRNumber128.TryFromFractionExact(n,d,out var v), v),
            (acc,x) => acc.Add(x), (acc,x) => acc.Subtract(x), (acc,x,y) => acc.AddProduct(x,y),
            (acc,r) => acc.ToDRNumber128(r), acc => acc.ToDRNumber128()));
    }

    static BigInteger Gcd(BigInteger a, BigInteger b) => BigInteger.GreatestCommonDivisor(a,b);

    static (BigInteger N, BigInteger D) Reduce(BigInteger n, BigInteger d)
    {
        if (d.Sign < 0) { n = -n; d = -d; }
        var g = Gcd(n,d);
        return g.IsZero || g.IsOne ? (n,d) : (n/g,d/g);
    }

    static void Run<T>(Ops<T> o) where T:struct,IComparable<T>,IEquatable<T>
    {
        var f = o.F;
        var rng = new Random(20270101 + f.Fraction);
        T Operand()
        {
            int bits = new[]{3,10,20,27,28,29,40}[rng.Next(7)];
            long a = rng.NextInt64(-(1L<<bits),(1L<<bits)+1);
            long b = rng.NextInt64(1,(1L<<bits)+1);
            int scale = rng.Next(4)==0 ? rng.Next(-200,201) : rng.Next(-8,9);
            var (n,d) = Oracle.Scale(a,b,scale);
            return o.Make(n,d);
        }

        // ---- ordering and hashing -------------------------------------------------
        var words = new List<T>();
        for (int i=0;i<3000;i++)
        {
            UInt128 sign = rng.Next(2)==0 ? 0 : f.Sign;
            if (i%2==0)
            {
                int e = rng.Next(f.MinRational,f.MaxRational+1);
                ulong p = (ulong)rng.NextInt64(1,1L<<f.Field);
                ulong q = (ulong)rng.NextInt64(1,1L<<f.Field);
                words.Add(o.Raw(f.Mode | sign | ((UInt128)(e & ((1<<f.ExpBits)-1)) << (2*f.Field)) | ((UInt128)p<<f.Field) | q));
            }
            else
            {
                int field = rng.Next(4)==0 ? rng.Next(0,2*f.Bias+1) : f.Bias + rng.Next(-70,71);
                UInt128 fraction = ((UInt128)(ulong)rng.NextInt64() << 64 | (ulong)rng.NextInt64()) & ((UInt128.One<<f.Fraction)-1);
                fraction >>= rng.Next(0,f.Fraction+1);
                fraction <<= rng.Next(0,f.Fraction);
                fraction &= (UInt128.One<<f.Fraction)-1;
                words.Add(o.Raw(sign | ((UInt128)field<<f.Fraction) | fraction));
            }
        }
        words.AddRange(new[]{o.Make(0,1),o.Make(1,1),o.Make(-1,1),o.Make(1,3),o.Make(-1,3)});
        for (int i=0;i<300_000;i++)
        {
            var x = words[rng.Next(words.Count)];
            var y = words[rng.Next(words.Count)];
            var a = o.Fraction(x); var b = o.Fraction(y);
            int expected = Math.Sign((a.N*b.D).CompareTo(b.N*a.D));
            Check(Math.Sign(x.CompareTo(y)) == expected, o.Name+" CompareTo");
            Check(x.Equals(y) == (expected==0) && (expected!=0 || x.GetHashCode()==y.GetHashCode()), o.Name+" Equals");
        }
        foreach (var x in words)
        {
            var (n,d) = o.Fraction(x);
            var again = o.Make(n,d);
            Check(x.CompareTo(again)==0 && x.GetHashCode()==again.GetHashCode(), o.Name+" re-encoded hash");
        }
        for (int i=0;i<20000;i++)
        {
            int n = rng.Next(1,1<<15), d = rng.Next(1,1<<15), k = rng.Next(1,1<<11), e = rng.Next(-3,4);
            if (rng.Next(2)==0) n = -n;
            UInt128 sign = n < 0 ? f.Sign : 0;
            UInt128 mask = (UInt128)((1<<f.ExpBits)-1);
            var canonical = o.Make(Oracle.Scale(n,d,e).N,Oracle.Scale(n,d,e).D);
            var alternate = o.Raw(f.Mode | sign | ((UInt128)(e & (int)mask) << (2*f.Field)) |
                ((UInt128)(Math.Abs(n)*(long)k) << f.Field) | (UInt128)(d*(long)k));
            Check(canonical.Equals(alternate) && canonical.GetHashCode()==alternate.GetHashCode() &&
                  canonical.CompareTo(alternate)==0 && alternate.CompareTo(canonical)==0, o.Name+" alternate encodings");
        }
        Console.WriteLine($"PASS {o.Name}: CompareTo/Equals/GetHashCode against exact cross products");

        // ---- exact-or-fail and binary rounding ------------------------------------
        int exactCount=0, inexactCount=0, binaryDiffers=0;
        for (int i=0;i<6000;i++)
        {
            T x = Operand(), y = Operand();
            int op = i&3;
            var a = o.Fraction(x); var b = o.Fraction(y);
            if (op==3 && b.N.IsZero) continue;
            var (n,d) = op switch
            {
                0 => Reduce(a.N*b.D+b.N*a.D,a.D*b.D),
                1 => Reduce(a.N*b.D-b.N*a.D,a.D*b.D),
                2 => Reduce(a.N*b.N,a.D*b.D),
                _ => Reduce(a.N*b.D,a.D*b.N),
            };
            UInt128 nearest = n.IsZero ? 0 : Oracle.Nearest(n,d,f);
            var back = o.Fraction(o.Raw(nearest));
            bool exact = back.N == n && back.D == d;
            UInt128 binary = exact ? nearest : Oracle.NearestBinary(n,d,f);
            if (exact) exactCount++; else inexactCount++;
            if (binary != nearest) binaryDiffers++;

            Check(o.Bits(o.Plain[op](x,y)) == nearest, o.Name+" default rounding op"+op);
            Check(o.Bits(o.WithRounding[op](x,y,Rounding.BestFraction)) == nearest, o.Name+" BestFraction op"+op);
            Check(o.Bits(o.WithRounding[op](x,y,Rounding.Binary)) == binary, $"{o.Name} Binary op{op} {n}/{d}");
            bool ok = o.Try[op](x,y,out var result);
            Check(ok == exact, $"{o.Name} Try op{op} exactness {n}/{d}");
            Check(o.Bits(result) == (exact ? nearest : 0), o.Name+" Try result");
            if (exact) Check(o.Bits(o.Checked[op](x,y)) == nearest, o.Name+" Checked");
            else
            {
                try { o.Checked[op](x,y); }
                catch (InexactResultException) { continue; }
                throw new InvalidOperationException(o.Name+" Checked must throw");
            }
        }
        Check(exactCount>500 && inexactCount>500 && binaryDiffers>20, o.Name+" coverage of exact/inexact/binary-different cases");

        var big = BigInteger.One << (f.Field-1);
        var near1 = o.Make(big-3,big+1);
        var near2 = o.Make(big-5,big+3);
        Check(!o.Try[2](near1,near2,out _), o.Name+" inexact product");
        try { o.Checked[2](near1,near2); throw new InvalidOperationException(o.Name+" expected Inexact"); }
        catch (InexactResultException) { }
        try { o.Try[3](near1,o.Make(0,1),out _); throw new InvalidOperationException(o.Name+" expected DivideByZero"); }
        catch (DivideByZeroException) { }
        foreach (int shift in new[]{140,300,900})
        {
            var (ok,v) = o.FromExact(BigInteger.One<<shift,1);
            Check(ok && o.Bits(v)==Oracle.Nearest(BigInteger.One<<shift,1,f), o.Name+" exact wide power of two");
            (ok,_) = o.FromExact((BigInteger.One<<shift)+1,1);
            Check(!ok, o.Name+" wide inexact");
            (ok,v) = o.FromExact(-3,BigInteger.One<<shift);
            Check(ok && o.Bits(v)==Oracle.Nearest(-3,BigInteger.One<<shift,f), o.Name+" exact wide dyadic fraction");
        }
        Console.WriteLine($"PASS {o.Name}: exact-or-fail and Rounding.Binary against the oracle ({exactCount:N0} exact, {inexactCount:N0} inexact, {binaryDiffers:N0} where binary differs from best)");

        // ---- exact accumulator ----------------------------------------------------
        int wideRuns=0, fastRuns=0;
        for (int run=0; run<400; run++)
        {
            var acc = new ExactAccumulator();
            BigInteger sn = 0, sd = 1;
            int kind = run%5, terms = rng.Next(1,60);
            for (int i=0;i<terms;i++)
            {
                T x, y = default;
                bool product = kind==4 && i%2==0;
                switch (kind)
                {
                    case 0: x = o.Make(rng.Next(-5000,5001),60); break;                // one denominator
                    case 1: x = o.Make(rng.Next(-1000,1001),rng.Next(1,1001)); break;   // many denominators
                    case 2: x = Operand(); break;                                       // wide exponents
                    case 3: x = o.Make(rng.Next(-90,91),rng.Next(1,100)); break;
                    default: x = Operand(); y = Operand(); break;
                }
                var a = o.Fraction(x);
                if (product)
                {
                    var b = o.Fraction(y);
                    o.AccumulateProduct(acc,x,y);
                    (sn,sd) = Reduce(sn*a.D*b.D + a.N*b.N*sd, sd*a.D*b.D);
                }
                else if (rng.Next(4)==0)
                {
                    o.Deduct(acc,x);
                    (sn,sd) = Reduce(sn*a.D - a.N*sd, sd*a.D);
                }
                else
                {
                    o.Accumulate(acc,x);
                    (sn,sd) = Reduce(sn*a.D + a.N*sd, sd*a.D);
                }
            }
            var (rn,rd) = acc.ToFraction();
            Check(rn==sn && rd==sd, $"{o.Name} accumulator exact sum, kind {kind}");
            Check(acc.IsZero == sn.IsZero, o.Name+" accumulator zero");
            UInt128 expected = sn.IsZero ? 0 : Oracle.Nearest(sn,sd,f);
            Check(o.Bits(o.FinishDefault(acc)) == expected, $"{o.Name} accumulator single rounding, kind {kind}");
            if (acc.IsWide) wideRuns++; else fastRuns++;
            if (kind==0) Check(!acc.IsWide, o.Name+" common denominator stays in fixed width");
            // Cancellation back to zero.
            var cancel = new ExactAccumulator();
            var z = Operand();
            o.Accumulate(cancel,z); o.Accumulate(cancel,z); o.Deduct(cancel,z); o.Deduct(cancel,z);
            Check(cancel.IsZero && o.Bits(o.FinishDefault(cancel))==0, o.Name+" accumulator cancellation");
        }
        Check(wideRuns>20 && fastRuns>100, o.Name+" accumulator covers both states");
        Console.WriteLine($"PASS {o.Name}: accumulator sums equal exact fractions and round once ({fastRuns} fixed-width, {wideRuns} wide runs)");
    }
}
