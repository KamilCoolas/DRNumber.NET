using System.Numerics;
using DRNumber;

static class ConsolidationChecks
{
    private static int assertions;
    private static int boundedRemainders;
    private const ulong FieldLimit = (1UL << 58) - 1;
    private static readonly Layout Wide = new(111, 16383, 58, 10);

    internal static void Run()
    {
        VerifySeparated();
        VerifyRemainders();
        VerifyFractionText();
        Console.WriteLine($"PASS consolidation: {assertions:N0} assertions, {boundedRemainders:N0} bounded exact remainders");
    }

    private static void VerifySeparated()
    {
        var random = new Random(0xD808);
        foreach (int dominantScale in new[] { -340, -80, 0, 187, 511 })
            foreach (int gap in new[] { 117, 120, 121, 165, 174, 175, 176, 177, 178, 200, 300, 514 })
            {
                int minorScale = Math.Max(-512, dominantScale - gap);
                var dominant = Raw(FieldLimit - 2, 17, dominantScale);
                var small = Raw(11, 17, minorScale);
                TestAdd(dominant, small);
                TestAdd(-dominant, small);
                TestAdd(small, -dominant);
                TestAdd(Raw(12, 3, dominantScale), -small); // Dyadic alias.

                var exact = DRNumber128.FromBigInteger(
                    ((BigInteger.One << 109) + random.NextInt64(1L << 45)) << Math.Max(0, dominantScale));
                TestAdd(exact, small);
                TestAdd(-small, exact);
            }

        TestAdd(Raw(1, FieldLimit, 0), Raw(FieldLimit, 1, -121));
        TestAdd(DRNumber128.MaxValue, Raw(1, 7, -512));
        TestAdd(DRNumber128.FromBits(1), Raw(1, FieldLimit, -512));
        TestAdd(DRNumber128.FromBits(UInt128.One << 111), Raw(1, 7, -511));
    }

    private static void TestAdd(DRNumber128 x, DRNumber128 y)
    {
        var (a, b) = x.AsFraction();
        var (c, d) = y.AsFraction();
        BigInteger n = a * d + b * c, den = b * d;
        foreach (var policy in new[] { Rounding.BestFraction, Rounding.Binary })
        {
            var word = DRNumber128.FromFraction(n, den, policy).Bits;
            UInt128 actualWord = DRNumber128.Add(x, y, policy).Bits;
            Is(actualWord == word, $"separated add word {x.Bits:X32} {y.Bits:X32} {policy}: {actualWord:X32} vs {word:X32}");
            Is(DRNumber128.Subtract(x, -y, policy).Bits == word, "separated subtract word");
        }
        bool expect = DRNumber128.TryFromFractionExact(n, den, out var exact);
        Is(DRNumber128.TryAddExact(x, y, out var actual) == expect && actual.Bits == exact.Bits, "separated exact status");
    }

    private static void VerifyRemainders()
    {
        var random = new Random(0x69FB);
        int[] shifts = [-130, -129, -128, -127, -65, -64, -63, -1, 0, 1, 62, 63, 64, 65,
            126, 127, 128, 129, 130, 190, 511, 4096, 16000];
        foreach (int shift in shifts)
        {
            var p = Oracle.Scale(17, 1, shift);
            TestRemainder(DRNumber128.FromFraction(p.N, p.D), DRNumber128.FromInt64(22), true);
            TestRemainder(DRNumber128.FromFraction(-p.N, p.D), -DRNumber128.FromInt64(29), true);
            TestRemainder(DRNumber128.FromFraction(p.N, p.D),
                DRNumber128.FromBigInteger((BigInteger.One << 104) + 77), true);
            TestRemainder(DRNumber128.FromFraction(p.N, p.D), Raw(23, 31, -8), true);
        }

        for (int i = 0; i < 100; i++)
        {
            ulong a = (ulong)random.NextInt64(1, 1L << 57);
            ulong b = (ulong)random.NextInt64(1, 1L << 57);
            ulong c = (ulong)random.NextInt64(1, 1L << 57);
            ulong d = (ulong)random.NextInt64(1, 1L << 57);
            var x = Raw(a, b, random.Next(-512, 512));
            var y = Raw(c, i % 4 == 0 ? b : d, random.Next(-512, 512));
            if ((i & 1) == 1) x = -x;
            if ((i & 2) != 0) y = -y;
            TestRemainder(x, y, true);
            TestRemainder(y, x, true);
        }

        var odd = DRNumber128.FromBits(((UInt128)16383 << 111) | 1);
        TestRemainder(odd, Raw(FieldLimit, FieldLimit - 2, -500), false);
        TestRemainder(-Raw(14, 14, 0), Raw(6, 4, 0), true);
        TestRemainder(DRNumber128.FromBits(1), DRNumber128.MaxValue, true);
        TestRemainder(DRNumber128.MaxValue, DRNumber128.FromBits(1), true);
        TestRemainder(DRNumber128.Zero, DRNumber128.One, true);
        TestRemainder(DRNumber128.One, DRNumber128.One, true);
        try { _ = DRNumber128.One % DRNumber128.Zero; }
        catch (DivideByZeroException) { assertions++; return; }
        throw new InvalidOperationException("Consolidation: expected zero-divisor exception");
    }

    private static void TestRemainder(DRNumber128 x, DRNumber128 y, bool expectBounded)
    {
        var (a, b) = x.AsFraction();
        var (c, d) = y.AsFraction();
        BigInteger q = a * d / (b * c);
        BigInteger n = a * d - q * b * c, den = b * d;
        foreach (var mode in new[] { Rounding.BestFraction, Rounding.Binary })
        {
            var result = DRNumber128.Remainder(x, y, mode);
            Is(result.Bits == DRNumber128.FromFraction(n, den, mode).Bits, "remainder canonical word");
        }

        x.Parts(out bool negative, out var an, out ulong ad, out int ae);
        y.Parts(out _, out var bn, out ulong bd, out int be);
        bool admitted = ScaledRemainder.TryCompute(an, ad, ae, bn, bd, be, out var rn, out var rd, out int e);
        Is(admitted == expectBounded, "bounded remainder admission");
        if (admitted)
        {
            var value = Oracle.Scale(negative ? -(BigInteger)rn : (BigInteger)rn, (BigInteger)rd, e);
            Is(value.N * den == n * value.D, "bounded remainder exact intermediate");
            boundedRemainders++;
        }
    }

    private static void VerifyFractionText()
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var custom = (System.Globalization.NumberFormatInfo)inv.NumberFormat.Clone();
        custom.NegativeSign = "−";
        custom.PositiveSign = "⊕";
        foreach (var (text, n, d, provider) in new (string, BigInteger, BigInteger, IFormatProvider)[]
        {
            ("13/17", 13, 17, inv), ("  7 / -13  ", 7, -13, inv),
            ("−17/⊕23", -17, 23, custom), ("-9223372036854775808/-9223372036854775808", long.MinValue, long.MinValue, inv),
            ("9223372036854775808/81", BigInteger.One << 63, 81, inv),
            ("123456789012345678901234567890/23", BigInteger.Parse("123456789012345678901234567890", inv), 23, inv)
        })
        {
            Is(DRNumber64.Parse(text, provider).Bits == DRNumber64.FromFraction(n, d).Bits, "compact text DR64");
            Is(DRNumber128.Parse(text, provider).Bits == DRNumber128.FromFraction(n, d).Bits, "compact text DR128");
            bool e64 = DRNumber64.TryFromFractionExact(n, d, out var a64);
            bool e128 = DRNumber128.TryFromFractionExact(n, d, out var a128);
            Is(DRNumber64.TryParseExact(text, provider, out var b64) == e64 && a64.Bits == b64.Bits, "exact compact text DR64");
            Is(DRNumber128.TryParseExact(text, provider, out var b128) == e128 && a128.Bits == b128.Bits, "exact compact text DR128");
        }
        foreach (string invalid in new[] { "1/0", "1/2/3", "1/3\0", "1\0/3", "x/2" })
            Is(!DRNumber64.TryParse(invalid, inv, out _) && !DRNumber128.TryParse(invalid, inv, out _),
                "invalid compact fraction");
    }

    private static DRNumber128 Raw(ulong p, ulong q, int exponent) =>
        DRNumber128.FromBits(Wide.Mode | ((UInt128)(exponent & 1023) << 116) | ((UInt128)p << 58) | q);

    private static void Is(bool success, string detail)
    {
        if (!success) throw new InvalidOperationException($"Consolidation: {detail}");
        assertions++;
    }
}
