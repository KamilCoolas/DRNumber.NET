using System.Globalization;
using System.Numerics;
using System.Text.Json;
using DRNumber;

static class CertifiedTieChecks
{
    internal static void Run()
    {
        int count = 0, witnessed = 0;
        var kinds = new HashSet<(int, string)>();
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "certified-ties.jsonl");
        foreach (var line in File.ReadLines(path))
        {
            using var document = JsonDocument.Parse(line);
            var row = document.RootElement;
            int width = row.GetProperty("width").GetInt32();
            kinds.Add((width, row.GetProperty("kind").GetString()!));
            var id = row.GetProperty("id").GetString();
            Layout layout = width == 64 ? new(51, 1023, 28, 6) : new(111, 16383, 58, 10);
            var n = BigInteger.Parse(row.GetProperty("numerator").GetString()!, CultureInfo.InvariantCulture);
            var d = BigInteger.Parse(row.GetProperty("denominator").GetString()!, CultureInfo.InvariantCulture);
            (n, d) = Oracle.Scale(n, d, row.GetProperty("exponent").GetInt32());

            var left = Decode(Word("left"), layout);
            var right = Decode(Word("right"), layout);
            var leftError = n * left.D - left.N * d;
            var rightError = right.N * d - n * right.D;
            Require(leftError.Sign > 0 && rightError.Sign > 0 && leftError * right.D == rightError * left.D,
                "midpoint of two distinct valid endpoints");
            Check(n, "expected");
            Check(-n, "negativeExpected");
            count += 2;

            void Check(BigInteger signed, string key)
            {
                var best = Oracle.Nearest(signed, d, layout, fullSweep: true);
                var binary = Oracle.NearestBinary(signed, d, layout);
                Require((best & ~layout.Sign) == Word("left") || (best & ~layout.Sign) == Word("right"),
                    "global nearest endpoint");
                Require(best == Word(key), "independent canonical certificate");
                Require(Encode(signed, Rounding.BestFraction) == best, "BestFraction word");
                Require(Encode(signed, Rounding.Binary) == binary, "Binary word");
                if (TryWitness(signed, d, layout, out var x, out var y))
                {
                    foreach (var policy in Enum.GetValues<Rounding>())
                    {
                        UInt128 quotient = width == 64
                            ? DRNumber64.Divide(DRNumber64.FromBits((ulong)x), DRNumber64.FromBits((ulong)y), policy).Bits
                            : DRNumber128.Divide(DRNumber128.FromBits(x), DRNumber128.FromBits(y), policy).Bits;
                        Require(quotient == (policy == Rounding.Binary ? binary : best), "division midpoint");
                    }
                    witnessed++;
                }
            }

            UInt128 Encode(BigInteger signed, Rounding policy) => width == 64
                ? DRNumber64.FromFraction(signed, d, policy).Bits
                : DRNumber128.FromFraction(signed, d, policy).Bits;

            UInt128 Word(string key) => UInt128.Parse(row.GetProperty(key).GetString()!,
                NumberStyles.HexNumber, CultureInfo.InvariantCulture);

            void Require(bool condition, string detail)
            {
                if (!condition)
                    throw new InvalidOperationException($"Certified tie {id}: {detail}");
            }
        }

        if (count != 1288 || kinds.Count != 8 || witnessed < 12)
            throw new InvalidOperationException("Incomplete midpoint coverage.");
        CheckLimits(64, new(51, 1023, 28, 6));
        CheckLimits(128, new(111, 16383, 58, 10));
        Console.WriteLine($"PASS {count} signed full-width certified ties, {witnessed} division witnesses, 14 boundary controls, both policies");
    }

    private static void CheckLimits(int width, Layout layout)
    {
        BigInteger maximum = (BigInteger.One << (layout.Bias + 1)) - (BigInteger.One << (layout.Bias - layout.Fraction));
        BigInteger midpoint = maximum + (BigInteger.One << (layout.Bias - layout.Fraction - 1));
        foreach (var policy in Enum.GetValues<Rounding>())
        {
            foreach (int sign in new[] { -1, 1 })
            {
                UInt128 expected = layout.MaxBinary | (sign < 0 ? layout.Sign : 0);
                if (Encode(sign * (midpoint - 1), 1) != expected)
                    throw new InvalidOperationException("Incorrect finite overflow neighbor.");
                foreach (int offset in new[] { 0, 1 })
                {
                    try { Encode(sign * (midpoint + offset), 1); }
                    catch (OverflowException) { continue; }
                    throw new InvalidOperationException("Expected overflow.");
                }
            }

            try { Encode(1, 0); }
            catch (DivideByZeroException) { continue; }
            throw new InvalidOperationException("Expected zero denominator failure.");

            UInt128 Encode(BigInteger n, BigInteger d) => width == 64
                ? DRNumber64.FromFraction(n, d, policy).Bits : DRNumber128.FromFraction(n, d, policy).Bits;
        }
    }

    private static bool TryWitness(BigInteger n, BigInteger d, Layout layout, out UInt128 x, out UInt128 y)
    {
        x = y = 0;
        var gcd = BigInteger.GreatestCommonDivisor(n, d);
        var a = BigInteger.Abs(n) / gcd;
        var b = d / gcd;
        int up = (int)BigInteger.TrailingZeroCount(a), down = (int)BigInteger.TrailingZeroCount(b);
        a >>= up;
        b >>= down;
        int topA = (int)a.GetBitLength() - 1, topB = (int)b.GetBitLength() - 1;
        if (topA > layout.Fraction || topB > layout.Fraction)
            return false;

        int scale = up - down;
        int minimum = 1 - layout.Bias - layout.Fraction;
        int least = Math.Max(minimum, minimum - scale);
        int most = Math.Min(layout.Bias - topB, layout.Bias - topA - scale);
        if (least > most)
            return false;
        int ey = Math.Clamp(0, least, most);
        x = Pack((UInt128)a, topA, ey + scale) | (n.Sign < 0 ? layout.Sign : 0);
        y = Pack((UInt128)b, topB, ey);
        return true;

        UInt128 Pack(UInt128 odd, int top, int exponent)
        {
            if (top + exponent < 1 - layout.Bias)
                return odd << (exponent - minimum);
            var normalized = odd << (layout.Fraction - top);
            return ((UInt128)(top + exponent + layout.Bias) << layout.Fraction)
                | (normalized ^ (UInt128.One << layout.Fraction));
        }
    }

    internal static (BigInteger N, BigInteger D) Decode(UInt128 word, Layout layout)
    {
        if ((word & layout.Mode) == 0)
            return Oracle.BinaryValue(word, layout);

        var limit = (UInt128.One << layout.Field) - 1;
        var numerator = (word >> layout.Field) & limit;
        var denominator = word & limit;
        int exponent = (int)((word >> (2 * layout.Field)) & ((UInt128.One << layout.ExpBits) - 1));
        if (exponent > layout.MaxRational)
            exponent -= 1 << layout.ExpBits;

        if (denominator == 0)
            throw new InvalidOperationException("Reserved rational endpoint");

        return Oracle.Scale((BigInteger)numerator, (BigInteger)denominator, exponent);
    }
}
