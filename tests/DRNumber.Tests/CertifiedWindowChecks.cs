using System.Numerics;
using DRNumber;

static class CertifiedWindowChecks
{
    internal static void Run()
    {
        // a+b=16g. Cancelling g keeps the third addition within UInt128.
        BigInteger a = 68719476737, b = 68719476751, g = 8589934593, k = 4294967297;
        BigInteger c = (BigInteger.One << 38) + 1;
        var state = new ExactAccumulator();
        state.AddFraction(k, g * a);
        state.AddFraction(k, g * b);
        state.AddFraction(1, c);
        var (sum, divisor) = state.ToFraction();
        if (state.IsWide || sum * a * b * c != divisor * (16 * k * c + a * b))
            throw new InvalidOperationException("Lost common odd factor before promotion");

        // A wide exact probe must still accept exact dyadics, including
        // negative exponents, and exact rationals in the wider layout.
        var power = BigInteger.One << 800;
        if (!DRNumber64.TryFromFractionExact(-power, 1, out var narrow) ||
            narrow.AsFraction() != (-power, BigInteger.One) ||
            !DRNumber64.TryFromFractionExact(1, power, out narrow) ||
            narrow.AsFraction() != (BigInteger.One, power) ||
            DRNumber64.TryFromFractionExact(power + 1, 1, out narrow) || narrow.Bits != 0)
            throw new InvalidOperationException("Wide exact probe in DR64");
        var scaled = BigInteger.One << 350;
        if (!DRNumber128.TryFromFractionExact(scaled, 3, out var wide) ||
            wide.AsFraction() != (scaled, new BigInteger(3)) ||
            DRNumber128.TryFromFractionExact(power + 1, 1, out wide) || wide.Bits != 0)
            throw new InvalidOperationException("Wide exact probe in DR128");

        var random = new Random(463938);
        int checks = 0;
        foreach (var f in new[] { new Layout(51, 1023, 28, 6), new Layout(111, 16383, 58, 10) })
        {
            foreach (int width in new[] { 129, 145, 192, 257, 457, 1025, 1259 })
            {
                foreach (int top in new[] { f.MinRational - 1, f.MinRational, -3, -1, 0, 7, f.MaxRational - 1, f.MaxRational })
                {
                    var bytes = new byte[(width + 7) / 8];
                    random.NextBytes(bytes);
                    var d = (BigInteger.One << width) + new BigInteger(bytes, true) % (BigInteger.One << width) + 1;
                    random.NextBytes(bytes);
                    var n = d + new BigInteger(bytes, true) % d;
                    foreach (var p in new[] { n, d + 1, 2 * d - 1 })
                    {
                        var (num, den) = Oracle.Scale(p, d, top);
                        foreach (var signed in new[] { num, -num })
                        {
                            var expected = Oracle.Nearest(signed, den, f);
                            UInt128 actual = f.Field == 28 ? DRNumber64.FromFraction(signed, den).Bits :
                                DRNumber128.FromFraction(signed, den).Bits;
                            if (actual != expected)
                                throw new InvalidOperationException($"Window mismatch {f.Field}/{width}/{top}: {actual:X} vs {expected:X}");
                            checks++;
                        }
                    }
                }
            }
        }
        Console.WriteLine($"PASS certified window {checks} signed large and near-boundary inputs");
    }
}
