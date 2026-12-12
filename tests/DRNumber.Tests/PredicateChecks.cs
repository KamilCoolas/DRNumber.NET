using System.Numerics;
using DRNumber;

// Orient2D against an exact BigInteger reference on stored values, across every stage of the predicate.
static class PredicateChecks
{
    static (BigInteger N, BigInteger D) Sub((BigInteger N, BigInteger D) a, (BigInteger N, BigInteger D) b) =>
        (a.N * b.D - b.N * a.D, a.D * b.D);

    static int Reference(params (BigInteger N, BigInteger D)[] p)
    {
        var l = Sub(p[2], p[0]); var r = Sub(p[5], p[1]);
        var s = Sub(p[3], p[1]); var t = Sub(p[4], p[0]);
        return (l.N * r.N * (s.D * t.D) - s.N * t.N * (l.D * r.D)).Sign;
    }

    public static void Run()
    {
        var rng = new Random(20270202);
        int[] seen = new int[3];
        long cases = 0;

        void Check64(params DRNumber64[] c)
        {
            int expected = Reference(c.Select(x => x.AsFraction()).ToArray());
            int actual = Predicates.Orient2D(c[0], c[1], c[2], c[3], c[4], c[5]);
            if (expected != actual) throw new InvalidOperationException($"Orient2D64 {expected} != {actual}: {string.Join(' ', c.Select(x => x.Bits.ToString("X")))}");
            seen[expected + 1]++;
            cases++;
        }
        void Check128(params DRNumber128[] c)
        {
            int expected = Reference(c.Select(x => x.AsFraction()).ToArray());
            int actual = Predicates.Orient2D(c[0], c[1], c[2], c[3], c[4], c[5]);
            if (expected != actual) throw new InvalidOperationException($"Orient2D128 {expected} != {actual}: {string.Join(' ', c.Select(x => x.Bits.ToString("X")))}");
            seen[expected + 1]++;
            cases++;
        }
        DRNumber64 F64(BigInteger n, BigInteger d) => DRNumber64.FromFraction(n, d);
        DRNumber128 F128(BigInteger n, BigInteger d) => DRNumber128.FromFraction(n, d);

        // Grid points, half exactly collinear and half one unit off.
        long[] denominators = { 1, 2, 3, 7, 10, 12, 60, 100, 360, 1001, 30000 };
        for (int i = 0; i < 60_000; i++)
        {
            long q = denominators[rng.Next(denominators.Length)];
            long ax = rng.Next(-300, 301), ay = rng.Next(-300, 301);
            long dx = rng.Next(-20, 21), dy = rng.Next(-20, 21);
            int m = rng.Next(-30, 30), n = rng.Next(-30, 30);
            long bx = ax + m * dx, by = ay + m * dy, cx = ax + n * dx, cy = ay + n * dy;
            if ((i & 1) == 1) { if (rng.Next(2) == 0) cx++; else cy--; }
            long scale = rng.Next(1, 4) == 1 ? 1000003 : 1;
            Check64(F64(ax, q * scale), F64(ay, q), F64(bx, q * scale), F64(by, q), F64(cx, q * scale), F64(cy, q));
            Check128(F128(ax, q * scale), F128(ay, q), F128(bx, q * scale), F128(by, q), F128(cx, q * scale), F128(cy, q));
        }

        // Random fractions with wide numerators and denominators: stages 2 and 3.
        for (int i = 0; i < 30_000; i++)
        {
            BigInteger R(int bits) => new BigInteger(rng.NextInt64(1L << Math.Min(bits, 62))) + 1;
            int bn = rng.Next(1, 29), bd = rng.Next(1, 29);
            DRNumber64 P() => F64(R(bn) * (rng.Next(2) == 0 ? 1 : -1), R(bd));
            Check64(P(), P(), P(), P(), P(), P());
            DRNumber128 Q() => F128(R(bn + 30) * (rng.Next(2) == 0 ? 1 : -1), R(bd + 30));
            Check128(Q(), Q(), Q(), Q(), Q(), Q());
        }

        // Binary values over a wide exponent range, including exact collinear triples c = a + t (b - a).
        for (int i = 0; i < 30_000; i++)
        {
            double R() => (rng.NextDouble() - 0.5) * Math.Pow(2, rng.Next(-60, 61));
            double ax = R(), ay = R();
            double dx = R(), dy = R();
            int t = rng.Next(-8, 9);
            double bx = ax + dx, by = ay + dy, cx = ax + t * dx, cy = ay + t * dy;   // mostly rounded
            Check64(DRNumber64.FromDouble(ax), DRNumber64.FromDouble(ay), DRNumber64.FromDouble(bx), DRNumber64.FromDouble(by),
                    DRNumber64.FromDouble(cx), DRNumber64.FromDouble(cy));
            Check128(DRNumber128.FromDouble(ax), DRNumber128.FromDouble(ay), DRNumber128.FromDouble(bx), DRNumber128.FromDouble(by),
                     DRNumber128.FromDouble(cx), DRNumber128.FromDouble(cy));
            // Exactly collinear: powers of two keep every value exact.
            double u = Math.Pow(2, rng.Next(-30, 31)) * rng.Next(1, 200), v = Math.Pow(2, rng.Next(-30, 31)) * rng.Next(1, 200);
            Check64(DRNumber64.FromDouble(0), DRNumber64.FromDouble(0), DRNumber64.FromDouble(u), DRNumber64.FromDouble(v),
                    DRNumber64.FromDouble(t * u), DRNumber64.FromDouble(t * v));
            Check128(DRNumber128.FromDouble(0), DRNumber128.FromDouble(0), DRNumber128.FromDouble(u), DRNumber128.FromDouble(v),
                     DRNumber128.FromDouble(t * u), DRNumber128.FromDouble(t * v));
        }

        // Extreme magnitudes: outside the double filter and the 61-bit stage.
        double[] extremes = { 0, 1e-300, -1e-300, 1e300, -1e300, 1, -1, 3e-310, 2.5, 1e150, 1e-150 };
        for (int i = 0; i < 20_000; i++)
        {
            double P() => extremes[rng.Next(extremes.Length)] * (rng.Next(1, 4));
            var c = Enumerable.Range(0, 6).Select(_ => P()).ToArray();
            Check64(c.Select(DRNumber64.FromDouble).ToArray());
            Check128(c.Select(DRNumber128.FromDouble).ToArray());
        }

        // Near-collinear points whose determinant is smaller than the double error bound: stage 2 decides.
        for (int i = 0; i < 20_000; i++)
        {
            BigInteger d = (BigInteger.One << rng.Next(20, 28)) + rng.Next(1, 1000);
            BigInteger k = rng.Next(1, 1 << 20);
            BigInteger a = rng.Next(1, 1 << 20), b = rng.Next(1, 1 << 20);
            // (0,0), (k, k*a/b) and a third point on or next to that line.
            var px = F64(k, d); var py = F64(k * a, d * b);
            var qx = F64(2 * k, d); var qy = F64(2 * k * a, d * b);
            int bump = rng.Next(-1, 2);
            var qy2 = F64(2 * k * a + bump, d * b);
            Check64(F64(0, 1), F64(0, 1), px, py, qx, rng.Next(2) == 0 ? qy : qy2);
            Check128(F128(0, 1), F128(0, 1), F128(k, d), F128(k * a, d * b), F128(2 * k, d), F128(2 * k * a + bump, d * b));
        }
        if (seen[0] == 0 || seen[1] == 0 || seen[2] == 0) throw new InvalidOperationException("Orient2D coverage");
        Console.WriteLine($"PASS Orient2D: {cases:N0} cases against BigInteger (negative {seen[0]:N0}, zero {seen[1]:N0}, positive {seen[2]:N0})");
    }
}
