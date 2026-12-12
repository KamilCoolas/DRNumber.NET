using System.Numerics;

// Brute-force reference for the whole-format oracle. Enumerate legal positive
// encodings and mirror every probe to test sign handling and canonical zero.
static class MiniFormatChecks
{
    internal static void Run()
    {
        CheckGrid(new Layout(3, 3, 2, 2));
        CheckGrid(new Layout(4, 3, 2, 3));
    }

    private static void CheckGrid(Layout layout)
    {
        var encodings = EnumerateNonnegative(layout);
        var values = encodings.Select(entry => entry.Value).Distinct().Order().ToArray();
        int queries = 0;
        for (int i = 0; i < values.Length; i++)
        {
            Check(values[i]);
            if (i == 0) continue;
            var lower = values[i - 1];
            var upper = values[i];
            BigInteger left = lower.N * upper.D;
            BigInteger right = upper.N * lower.D;
            BigInteger denominator = 4 * lower.D * upper.D;
            Check(new(3 * left + right, denominator));
            Check(new(2 * left + 2 * right, denominator));
            Check(new(left + 3 * right, denominator));
        }
        Console.WriteLine($"PASS exhaustive mini-format: {encodings.Count} nonnegative encodings, {queries} signed queries");

        void Check(Ratio input)
        {
            Encoding best = encodings[0], binary = best;
            foreach (var entry in encodings)
            {
                if (IsBetter(entry, best, input)) best = entry;
                if (entry.Binary && IsBetter(entry, binary, input)) binary = entry;
            }
            Verify(input.N, best.Word, binary.Word);
            if (input.N != 0)
                Verify(-input.N, Signed(best.Word), Signed(binary.Word));

            UInt128 Signed(UInt128 word) => word == 0 ? 0 : word | layout.Sign;

            void Verify(BigInteger numerator, UInt128 expected, UInt128 expectedBinary)
            {
                if (Oracle.Nearest(numerator, input.D, layout) != expected ||
                    Oracle.NearestBinary(numerator, input.D, layout) != expectedBinary)
                    throw new InvalidOperationException($"Mini-format oracle mismatch for {numerator}/{input.D}");
                queries++;
            }
        }
    }

    internal static List<Encoding> EnumerateNonnegative(Layout layout, bool includeRationalZero = false)
    {
        var encodings = new List<Encoding>();
        int binaryWords = (2 * layout.Bias + 1) << layout.Fraction;
        int fractionUnit = 1 << layout.Fraction;
        for (int word = 0; word < binaryWords; word++)
        {
            int exponent = word / fractionUnit;
            int significand = word % fractionUnit + (exponent == 0 ? 0 : fractionUnit);
            encodings.Add(new((uint)word, Scale(significand, 1,
                Math.Max(exponent, 1) - layout.Bias - layout.Fraction), true, 0));
        }

        int fieldLimit = (1 << layout.Field) - 1;
        int exponentLimit = 1 << (layout.ExpBits - 1);
        for (int exponent = -exponentLimit; exponent < exponentLimit; exponent++)
        for (int n = includeRationalZero ? 0 : 1; n <= fieldLimit; n++)
        for (int d = 1; d <= fieldLimit; d++)
        {
            UInt128 exponentBits = (uint)(exponent & (2 * exponentLimit - 1));
            UInt128 word = layout.Mode | (exponentBits << (2 * layout.Field)) |
                ((UInt128)(uint)n << layout.Field) | (uint)d;
            encodings.Add(new(word, Scale(n, d, exponent), false, exponent));
        }

        return encodings;
    }

    internal static bool IsBetter(Encoding candidate, Encoding current, Ratio input)
    {
        var delta = BigInteger.Abs(candidate.Value.N * input.D - input.N * candidate.Value.D);
        var bestDelta = BigInteger.Abs(current.Value.N * input.D - input.N * current.Value.D);
        int comparison = (delta * current.Value.D).CompareTo(bestDelta * candidate.Value.D);
        if (comparison != 0) return comparison < 0;
        if (candidate.Binary != current.Binary) return candidate.Binary;
        if (candidate.Binary) return (candidate.Word & 1) == 0 && (current.Word & 1) != 0;
        if (candidate.Exponent != current.Exponent) return candidate.Exponent < current.Exponent;
        comparison = candidate.Value.CompareTo(current.Value);
        return comparison != 0 ? comparison < 0 : candidate.Word < current.Word;
    }

    private static Ratio Scale(int n, int d, int exponent) =>
        new((BigInteger)n << Math.Max(0, exponent), (BigInteger)d << Math.Max(0, -exponent));

    internal readonly record struct Encoding(UInt128 Word, Ratio Value, bool Binary, int Exponent);

    internal readonly record struct Ratio : IComparable<Ratio>
    {
        public Ratio(BigInteger n, BigInteger d)
        {
            BigInteger gcd = BigInteger.GreatestCommonDivisor(n, d);
            N = n / gcd;
            D = d / gcd;
        }

        public BigInteger N { get; }
        public BigInteger D { get; }

        public int CompareTo(Ratio other) => (N * other.D).CompareTo(other.N * D);
    }
}
