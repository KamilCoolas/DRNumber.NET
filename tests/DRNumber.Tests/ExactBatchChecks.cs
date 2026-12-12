using System.Numerics;
using DRNumber;
using Rationals;

static class ExactBatchChecks
{
    private static int assertions;
    private static readonly Rational Zero = new(0, 1);

    internal static void Run()
    {
        Width(static (n, d) => DRNumber64.FromFraction(n, d), v => v.AsFraction(), v => v.Bits,
            DRNumber64.FromFraction, DRNumber64.TryFromFractionExact, DRNumber64.Sum, DRNumber64.DotProduct,
            DRNumber64.TrySumExact, DRNumber64.TryDotProductExact, Statistics64.Summarize,
            (a, v) => a.AddRange(v), (a, x, y) => a.AddProducts(x, y), (a, r) => a.ToDRNumber64(r),
            (m, x, y) => m.AddRange(x, y), (m, r) => m.ToStatistics64(r), new Layout(51, 1023, 28, 6));
        Width(static (n, d) => DRNumber128.FromFraction(n, d), v => v.AsFraction(), v => v.Bits,
            DRNumber128.FromFraction, DRNumber128.TryFromFractionExact, DRNumber128.Sum, DRNumber128.DotProduct,
            DRNumber128.TrySumExact, DRNumber128.TryDotProductExact, Statistics128.Summarize,
            (a, v) => a.AddRange(v), (a, x, y) => a.AddProducts(x, y), (a, r) => a.ToDRNumber128(r),
            (m, x, y) => m.AddRange(x, y), (m, r) => m.ToStatistics128(r), new Layout(111, 16383, 58, 10));

        CheckOverflow(DRNumber64.MaxValue, DRNumber64.One, DRNumber64.Sum, DRNumber64.DotProduct, DRNumber64.TrySumExact);
        CheckOverflow(DRNumber128.MaxValue, DRNumber128.One, DRNumber128.Sum, DRNumber128.DotProduct, DRNumber128.TrySumExact);
        CheckRoundingWitness();
        CheckWideMerge();
        Console.WriteLine($"PASS exact batch operations: {assertions:N0} independent assertions across both widths");
    }

    private delegate T Sum<T>(ReadOnlySpan<T> values, Rounding rounding);
    private delegate T Dot<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Rounding rounding);
    private delegate bool TrySum<T>(ReadOnlySpan<T> values, out T result);
    private delegate bool TryDot<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, out T result);
    private delegate bool TryFraction<T>(BigInteger n, BigInteger d, out T result);
    private delegate BatchStatistics<T> Summarize<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Rounding rounding)
        where T : struct;

    private static void Width<T>(Func<BigInteger, BigInteger, T> make,
        Func<T, (BigInteger N, BigInteger D)> fraction, Func<T, UInt128> bits,
        Func<BigInteger, BigInteger, Rounding, T> round, TryFraction<T> tryFraction,
        Sum<T> sum, Dot<T> dot, TrySum<T> trySum, TryDot<T> tryDot, Summarize<T> summarize,
        Action<ExactAccumulator, T[]> add, Action<ExactAccumulator, T[], T[]> addProducts,
        Func<ExactAccumulator, Rounding, T> encode, Action<ExactMoments, T[], T[]> append,
        Func<ExactMomentsSnapshot, Rounding, BatchStatistics<T>> query, Layout layout) where T : struct
    {
        var random = new Random(0xD707);
        T[] unit = [make(1, 1)];
        foreach (var policy in new[] { Rounding.BestFraction, Rounding.Binary })
        {
            Is(bits(sum([], policy)) == 0 && bits(dot([], [], policy)) == 0, "empty reductions");
            Throws<ArgumentException>(() => dot(unit, [], policy), "unequal dot lengths");
            Throws<ArgumentException>(() => summarize([], [], policy), "empty summary");
            Throws<ArgumentException>(() => summarize(unit, [], policy), "unequal summary");
        }
        Is(trySum([], out var empty) && bits(empty) == 0 && tryDot([], [], out empty) && bits(empty) == 0,
            "empty exact status");
        var reusable = new ExactAccumulator();
        var moments = new ExactMoments();
        Throws<InvalidOperationException>(() => query(moments.Snapshot(), Rounding.BestFraction), "empty snapshot");
        Is(moments.Snapshot().FirstX is null, "empty first x");

        T[] aligned = [make(1, 7), make(2, 1), make(2, 7)];
        add(reusable, aligned);
        CheckState(reusable, new Rational(17, 7), "dividing denominator tick alignment");
        T[] cancel = [make(BigInteger.One << 410, 1), make(1, 3), make(-(BigInteger.One << 410), 1)];
        reusable.Clear();
        add(reusable, cancel);
        CheckState(reusable, new Rational(1, 3), "late rejection and extreme cancellation");
        var large = BigInteger.One << 400;
        var delta = BigInteger.One << (401 - layout.Fraction);
        T[] near = [make(large, 1), make(large + delta, 1), make(large + delta * 2, 1)];
        T[] increasing = [make(1, 1), make(3, 1), make(5, 1)];
        var (nearX, nearY) = (near.Select(value => RationalOf(fraction(value))).ToArray(),
            increasing.Select(value => RationalOf(fraction(value))).ToArray());
        foreach (var policy in new[] { Rounding.BestFraction, Rounding.Binary })
            CheckSummary(summarize(near, increasing, policy), nearX, nearY, Total(nearX), Total(nearY), policy);

        for (int test = 0; test < 90; test++)
        {
            int length = test < 3 ? 1 + test : random.Next(3, 26);
            var xs = new T[length];
            var ys = new T[length];
            for (int i = 0; i < length; i++)
            {
                BigInteger n = test == 2 ? 3 : random.Next(-900, 901) | 1;
                BigInteger m = random.Next(-900, 901) | 1;
                BigInteger d = test % 4 == 0 ? 1009 : 101 + i * 6;
                BigInteger e = test % 4 == 0 ? 1013 : 103 + i * 8;
                if (test % 9 == 0)
                {
                    if (i % 3 == 0) n <<= 370;
                    if (i % 5 == 0) e <<= 610;
                }
                if (test % 9 == 1 && i % 2 == 0) d <<= 301;
                if (test % 9 == 2 && i == length - 1 && length > 2) m <<= 90;
                if (test == 2) d = 13;
                xs[i] = make(n, d);
                ys[i] = make(m, e);
            }

            var x = xs.Select(value => RationalOf(fraction(value))).ToArray();
            var y = ys.Select(value => RationalOf(fraction(value))).ToArray();
            var sx = Total(x);
            var sy = Total(y);
            var sxy = Total(x.Zip(y, (a, b) => a * b));
            reusable.Clear();
            add(reusable, xs);
            CheckState(reusable, sx, "reused sum after reset");

            var partitions = new List<ExactAccumulator> { new() };
            var dotPartitions = new List<ExactAccumulator> { new() };
            var momentPartitions = new List<ExactMoments> { new() };
            for (int offset = 0; offset < length;)
            {
                int end = Math.Min(offset + random.Next(1, 6), length);
                var a = new ExactAccumulator();
                var p = new ExactAccumulator();
                var q = new ExactMoments();
                add(a, xs[offset..end]);
                addProducts(p, xs[offset..end], ys[offset..end]);
                append(q, xs[offset..end], ys[offset..end]);
                partitions.Add(a);
                dotPartitions.Add(p);
                momentPartitions.Add(q);
                offset = end;
            }
            var unbalanced = new ExactAccumulator();
            foreach (var part in Enumerable.Reverse(partitions))
                unbalanced.Merge(part);
            CheckState(unbalanced, sx, "reverse unbalanced merge");
            var balanced = Tree(dotPartitions, static (a, b) => a.Merge(b), 0, dotPartitions.Count);
            CheckState(balanced, sxy, "balanced dot merge");

            moments.Clear();
            append(moments, xs, ys);
            var snapshot = moments.Snapshot();
            var mergedMoments = Tree(momentPartitions, static (a, b) => a.Merge(b), 0, momentPartitions.Count);
            CheckTotals(snapshot, x, y);
            CheckTotals(mergedMoments.Snapshot(), x, y);
            moments.Clear();
            Is(moments.Count == 0, "moments reset count");
            CheckTotals(snapshot, x, y);
            mergedMoments.Merge(mergedMoments);
            Is(mergedMoments.Count == 2 * length && Matches(mergedMoments.Snapshot().SumXY, sxy + sxy),
                "self merge moments");
            balanced.Merge(balanced);
            CheckState(balanced, sxy + sxy, "self merge dot state");

            var reversedX = xs.Reverse().ToArray();
            var reversedY = ys.Reverse().ToArray();
            reusable.Clear();
            addProducts(reusable, reversedX, reversedY);
            CheckState(reusable, sxy, "reversed product order");
            Throws<ArgumentException>(() => addProducts(reusable, unit, []), "invalid append leaves state intact");
            CheckState(reusable, sxy, "mismatched append leaves state intact");

            foreach (var policy in new[] { Rounding.BestFraction, Rounding.Binary })
            {
                CheckRounded(sum(xs, policy), sx, policy, "sum word");
                CheckRounded(sum(reversedX, policy), sx, policy, "reversed sum word");
                CheckRounded(dot(xs, ys, policy), sxy, policy, "dot word");
                CheckRounded(encode(reusable, policy), sxy, policy, "reused dot word");
                CheckSummary(summarize(xs, ys, policy), x, y, sx, sy, policy);
                CheckSummary(query(snapshot, policy), x, y, sx, sy, policy);
            }

            var expectedSum = sx.CanonicalForm;
            var expectedDot = sxy.CanonicalForm;
            bool es = tryFraction(expectedSum.Numerator, expectedSum.Denominator, out var exactSum);
            bool ed = tryFraction(expectedDot.Numerator, expectedDot.Denominator, out var exactDot);
            Is(trySum(xs, out var actualSum) == es && bits(actualSum) == bits(exactSum), "sum exact status and word");
            Is(tryDot(xs, ys, out var actualDot) == ed && bits(actualDot) == bits(exactDot), "dot exact status and word");

            if (test < 12)
            {
                foreach (var (value, input) in new[] { (sum(xs, Rounding.BestFraction), sx), (dot(xs, ys, Rounding.BestFraction), sxy) })
                {
                    var exact = input.CanonicalForm;
                    UInt128 word = Oracle.Nearest(exact.Numerator, exact.Denominator, layout);
                    var wanted = RationalOf(fraction(round(exact.Numerator, exact.Denominator, Rounding.BestFraction)));
                    // The independent oracle can choose a different alias, so compare represented values.
                    var oracle = ReadOracle(word, layout);
                    Is(Matches(fraction(value), oracle) && Matches(fraction(value), wanted), "independent nearest value");
                }
            }
        }

        void CheckRounded(T actual, Rational expected, Rounding policy, string detail)
        {
            var value = expected.CanonicalForm;
            Is(bits(actual) == bits(round(value.Numerator, value.Denominator, policy)), detail);
        }

        void CheckSummary(BatchStatistics<T> output, Rational[] x, Rational[] y,
            Rational sx, Rational sy, Rounding policy)
        {
            int count = x.Length;
            Rational mx = (sx / count).CanonicalForm, my = (sy / count).CanonicalForm;
            var dx = x.Select(a => a - mx).ToArray();
            var dy = y.Select(b => b - my).ToArray();
            var vx = Total(dx.Select(a => a * a));
            var vy = Total(dy.Select(b => b * b));
            var cv = Total(dx.Zip(dy, (a, b) => a * b));
            Is(output.Count == count, "summary count");
            CheckRounded(output.MeanX, mx, policy, "batch mean x");
            CheckRounded(output.MeanY, my, policy, "batch mean y");
            CheckRounded(output.PopulationVarianceX, vx / count, policy, "population variance x");
            CheckRounded(output.PopulationVarianceY, vy / count, policy, "population variance y");
            CheckRounded(output.PopulationCovariance, cv / count, policy, "population covariance");
            if (count > 1)
            {
                CheckRounded(output.SampleVarianceX!.Value, vx / (count - 1), policy, "sample variance x");
                CheckRounded(output.SampleVarianceY!.Value, vy / (count - 1), policy, "sample variance y");
                CheckRounded(output.SampleCovariance!.Value, cv / (count - 1), policy, "sample covariance");
            }
            else
                Is(output.SampleVarianceX is null && output.SampleVarianceY is null &&
                    output.SampleCovariance is null, "singleton sample outputs");
            if (vx.Numerator.IsZero)
                Is(output.FitLine is null, "degenerate fit");
            else
            {
                Rational slope = cv / vx;
                CheckRounded(output.FitLine!.Value.Slope, slope, policy, "slope");
                CheckRounded(output.FitLine.Value.ValueAtFirstX, my + slope * (x[0] - mx), policy,
                    "fitted value uses first x rather than intercept");
            }
        }
    }

    private static Rational ReadOracle(UInt128 word, Layout layout)
    {
        UInt128 magnitude = word & ~layout.Sign;
        if ((magnitude & layout.Mode) == 0)
        {
            var (n, d) = Oracle.BinaryValue(magnitude, layout);
            return new((word & layout.Sign) != 0 ? -n : n, d);
        }

        UInt128 mask = (UInt128.One << layout.Field) - 1;
        int e = (int)((magnitude >> (layout.Field * 2)) & ((UInt128.One << layout.ExpBits) - 1));
        if (e > layout.MaxRational) e -= 1 << layout.ExpBits;
        BigInteger num = (BigInteger)((magnitude >> layout.Field) & mask);
        if ((word & layout.Sign) != 0) num = -num;
        return RationalOf(Oracle.Scale(num, (BigInteger)(magnitude & mask), e));
    }

    private static T Tree<T>(List<T> items, Action<T, T> merge, int start, int end)
    {
        if (end - start == 1) return items[start];
        int center = (start + end) / 2;
        T a = Tree(items, merge, start, center);
        T b = Tree(items, merge, center, end);
        merge(a, b);
        return a;
    }

    private static void CheckOverflow<T>(T maximum, T one, Sum<T> sum, Dot<T> dot, TrySum<T> trySum)
    {
        foreach (var policy in new[] { Rounding.BestFraction, Rounding.Binary })
        {
            Throws<OverflowException>(() => sum([maximum, maximum], policy), "final sum overflow");
            Throws<OverflowException>(() => dot([maximum, maximum], [one, one], policy), "final dot overflow");
        }
        Is(!trySum([maximum, maximum], out _), "exact sum overflow status");
    }

    private static void CheckRoundingWitness()
    {
        const int denominator = 266409997;
        DRNumber64[] values = [
            DRNumber64.FromFraction(197176689, denominator),
            DRNumber64.FromFraction(227114291, denominator),
            DRNumber64.FromFraction(255602863, denominator)
        ];
        _ = ExactBatch.SumPrefix<DRNumber64>(values, out int used);
        Is(used == values.Length, "rounding witness stays in bounded subtotal");
        Is(!DRNumber64.TrySumExact(values, out var exact) && exact.IsZero, "rounding witness is inexact");
        Is(DRNumber64.Sum(values).Bits == 0x8095850AC3A967F9UL &&
            DRNumber64.Sum(values, Rounding.Binary).Bits == 0x2002354EC51C6F6DUL,
            "bounded subtotal uses the requested final policy");
    }

    private static void CheckWideMerge()
    {
        BigInteger n = (BigInteger.One << 740) + 1;
        BigInteger d = (BigInteger.One << 710) + 19;
        var a = new ExactAccumulator();
        var b = new ExactAccumulator();
        a.AddFraction(7, 11);
        b.AddFraction(n, d);
        a.Merge(b);
        var expected = new Rational(7, 11) + new Rational(n, d);
        CheckState(a, expected, "compact into promoted exact merge");
        CheckState(b, new Rational(n, d), "merge does not mutate source");
        a.Merge(a);
        CheckState(a, expected + expected, "wide self merge");
        a.Clear();
        Is(!a.IsWide && a.IsZero, "clear promoted state");
        Is(a.TryToDRNumber64Exact(out var narrow) && narrow.IsZero &&
            a.TryToDRNumber128Exact(out var wide) && wide.IsZero, "zero exact export");
        a.Merge(b);
        CheckState(a, new Rational(n, d), "reuse after promotion");
    }

    private static void CheckTotals(ExactMomentsSnapshot snapshot, Rational[] x, Rational[] y)
    {
        Is(snapshot.Count == x.Length && Matches(snapshot.FirstX!.Value, x[0]), "moment count and first x");
        Is(Matches(snapshot.SumX, Total(x)) && Matches(snapshot.SumY, Total(y)), "exact first moments");
        Is(Matches(snapshot.SumXX, Total(x.Select(a => a * a))) &&
            Matches(snapshot.SumYY, Total(y.Select(b => b * b))) &&
            Matches(snapshot.SumXY, Total(x.Zip(y, (a, b) => a * b))), "exact second moments");
    }

    private static Rational Total(IEnumerable<Rational> values) =>
        values.Aggregate(Zero, static (acc, value) => (acc + value).CanonicalForm);

    private static Rational RationalOf((BigInteger N, BigInteger D) f) => new(f.N, f.D);

    private static bool Matches((BigInteger N, BigInteger D) f, Rational r)
    {
        var canonical = r.CanonicalForm;
        return f == (canonical.Numerator, canonical.Denominator);
    }

    private static void CheckState(ExactAccumulator state, Rational expected, string detail) =>
        Is(Matches(state.ToFraction(), expected), detail);

    private static void Is(bool success, string detail)
    {
        if (!success) throw new InvalidOperationException($"Exact batch: {detail}");
        assertions++;
    }

    private static void Throws<T>(Action action, string detail) where T : Exception
    {
        try { action(); }
        catch (T) { assertions++; return; }
        throw new InvalidOperationException($"Exact batch: expected {typeof(T).Name} for {detail}");
    }
}
