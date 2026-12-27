using System.Runtime.CompilerServices;

namespace DRNumber.Examples;

internal static class DataProcessing
{
    private static double Sequential(ReadOnlySpan<double> values)
    {
        double sum = 0;
        foreach (double value in values) sum += value;
        return sum;
    }

    private static void CheckSum(string name, Func<int, int> denominator, Fraction expected)
    {
        var narrow = new DRNumber64[64];
        var wide = new DRNumber128[64];
        var reference = Fraction.Zero;
        for (int i = 0; i < narrow.Length; i++)
        {
            int n = i % 11 - 5, d = denominator(i);
            reference += new Fraction(n, d);
            Example.Require(DRNumber64.TryFromFractionExact(n, d, out narrow[i]) &&
                DRNumber128.TryFromFractionExact(n, d, out wide[i]), name + " input");
        }
        Example.Require(reference == expected &&
            DRNumber64.TrySumExact(narrow, out var a) && Example.Decode(a) == reference &&
            DRNumber128.TrySumExact(wide, out var b) && Example.Decode(b) == reference,
            name + " exact total");
        Console.WriteLine($"{name} = {reference.N}/{reference.D}");
    }

    internal static void Run(bool scaling)
    {
        CheckSum("repeated-64", i => 3 + 2 * (i % 7), new Fraction(-3533, 3003));
        CheckSum("mixed-64", i => i % 2 == 0 ? 256 : 1009, new Fraction(-1329, 64576));

        foreach (int count in scaling ? new[] { 16, 64, 256, 1024, 10_000, 100_000, 1_000_000 } : new[] { 64 })
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            var narrow = new DRNumber64[count];
            long narrowArray = GC.GetAllocatedBytesForCurrentThread() - before;
            before = GC.GetAllocatedBytesForCurrentThread();
            var wide = new DRNumber128[count];
            long wideArray = GC.GetAllocatedBytesForCurrentThread() - before;
            var conventional = new double[count];
            var weights = new DRNumber64[count];
            var wideWeights = new DRNumber128[count];
            long sum = 0, dot = 0;
            for (int i = 0; i < count; i++)
            {
                int n = i % 11 - 5, w = i % 7 + 1;
                sum += n;
                dot += n * w;
                narrow[i] = DRNumber64.FromFraction(n, 1009);
                wide[i] = DRNumber128.FromFraction(n, 1009);
                conventional[i] = (double)n / 1009;
                weights[i] = DRNumber64.FromInt64(w);
                wideWeights[i] = DRNumber128.FromInt64(w);
            }

            Console.WriteLine($"n={count} DR64 payload={count * Unsafe.SizeOf<DRNumber64>()} allocated array={narrowArray}; " +
                $"DR128 payload={count * Unsafe.SizeOf<DRNumber128>()} allocated array={wideArray}");
            Fraction expectedSum = new(sum, 1009), expectedDot = new(dot, 1009);
            Example.Require(DRNumber64.TrySumExact(narrow, out var s) && Example.Decode(s) == expectedSum &&
                DRNumber128.TrySumExact(wide, out var t) && Example.Decode(t) == expectedSum &&
                DRNumber64.TryDotProductExact(narrow, weights, out var d) && Example.Decode(d) == expectedDot &&
                DRNumber128.TryDotProductExact(wide, wideWeights, out var e) && Example.Decode(e) == expectedDot,
                "Exact shared denominator sum and dot.");
            var reused = new ExactAccumulator();
            int iterations = Math.Clamp(32768 / count, 3, 256);
            Example.Measure("Double sequential sum", () => Sequential(conventional), Fraction.FromDouble, expectedSum, iterations);
            Example.Measure("Double Neumaier sum", () => Example.Neumaier(conventional), Fraction.FromDouble, expectedSum, iterations);
            Example.Measure("DR64 fresh sum", () => DRNumber64.Sum(narrow), Example.Decode, expectedSum, iterations);
            Example.Measure("DR128 fresh sum", () => DRNumber128.Sum(wide), Example.Decode, expectedSum, iterations);
            Example.Measure("DR64 exact dot", () => DRNumber64.DotProduct(narrow, weights), Example.Decode, expectedDot, iterations);
            Example.Measure("DR128 exact dot", () => DRNumber128.DotProduct(wide, wideWeights), Example.Decode, expectedDot, iterations);
            Example.Measure("Reused accumulator dot", () =>
            {
                reused.Clear();
                reused.AddProducts(narrow, weights);
                return reused.ToFraction();
            }, pair => new Fraction(pair), expectedDot, iterations);
            var first = new ExactAccumulator();
            var second = new ExactAccumulator();
            first.AddRange(wide.AsSpan(0, count / 2));
            second.AddRange(wide.AsSpan(count / 2));
            first.Merge(second);
            Example.Require(new Fraction(first.ToFraction()) == expectedSum, "Partitioned exact sum.");
        }

        int[] denominators = [1009, 1013, 1019, 1021, 1031, 1033, 1039, 1049, 1051, 1061, 1063, 1069, 1087, 1091, 1093, 1097];
        foreach (int distinct in new[] { 2, denominators.Length })
        {
            var source = denominators.Select((_, i) => new Fraction(1, denominators[i % distinct])).ToArray();
            var mixed = source.Append(Fraction.Scaled(1, 1, 900)).Append(Fraction.Scaled(-1, 1, 900)).ToArray();
            var wide = mixed.Select(x => x.To128()).ToArray();
            var state = new ExactAccumulator();
            state.AddRange(wide);
            var expected = mixed.Aggregate(Fraction.Zero, (x, y) => x + y);
            Example.Require(new Fraction(state.ToFraction()) == expected, "Exact denominator growth with cancellation.");
            Console.WriteLine($"distinct denominators={distinct}; exact denominator bits={expected.D.GetBitLength()}; " +
                $"DR128 final exact={DRNumber128.TrySumExact(wide, out _)}");
        }
    }
}
