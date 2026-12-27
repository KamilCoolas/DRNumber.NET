using System.Numerics;
using DRNumber;

static class CertifiedWindowChecks
{
    internal static void Run()
    {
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
