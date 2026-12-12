using System.Numerics;
using PeterO.Numbers;
using Rationals;

namespace DRNumber.Examples;

internal static class Statistics
{
    internal static void Run()
    {
        Fraction[] x = Enumerable.Range(0, 32).Select(i => new Fraction(4_000_000_000 * 1009L + i, 1009)).ToArray();
        Fraction[] y = x.Select(value => 2 * value - 11).ToArray();
        var meanX = x.Aggregate(Fraction.Zero, (a, b) => a + b) / x.Length;
        var meanY = y.Aggregate(Fraction.Zero, (a, b) => a + b) / y.Length;
        // Center the observations first, independently of ExactMoments' raw sums.
        var centered = x.Select(value => value - meanX).ToArray();
        var squares = centered.Aggregate(Fraction.Zero, (a, b) => a + b * b);
        var cross = centered.Zip(y, (dx, value) => dx * (value - meanY)).Aggregate(Fraction.Zero, (a, b) => a + b);
        Fraction variance = squares / x.Length;
        Console.WriteLine($"mean={meanX}; population variance={variance}; sample variance={squares / (x.Length - 1)}; " +
            $"population covariance={cross / x.Length}; slope={cross / squares}; fitted first={y[0]}");
        var rationalCentered = centered.Select(ThirdParty.ToRational).ToArray();
        var peterCentered = centered.Select(ThirdParty.ToPeter).ToArray();
        Example.Measure("Rationals centered", () => rationalCentered.Aggregate(Rational.Zero,
            (sum, v) => (sum + v * v).CanonicalForm) / new Rational(x.Length), ThirdParty.Decode, variance);
        Example.Measure("ERational centered", () => peterCentered.Aggregate(ERational.Zero,
            (sum, v) => sum.Add(v.Multiply(v)).ToLowestTerms()).Divide(x.Length), ThirdParty.Decode, variance);
        var dx = x.Select(f => f.ToDouble()).ToArray();
        var mx = x.Select(f => f.ToDecimal()).ToArray();
        var narrow = x.Select(f => f.To64()).ToArray();
        var wide = x.Select(f => f.To128()).ToArray();
        var wideY = y.Select(f => f.To128()).ToArray();
        var left = new ExactMoments();
        var right = new ExactMoments();
        left.AddRange(wide.AsSpan(0, 16), wideY.AsSpan(0, 16));
        right.AddRange(wide.AsSpan(16), wideY.AsSpan(16));
        left.Merge(right);
        var snapshot = left.Snapshot();
        var summary = snapshot.ToStatistics128();
        var fit = summary.FitLine ?? throw new InvalidOperationException("The offset fixture has nonzero x variance.");
        Example.Require(Example.Decode(summary.PopulationVarianceX) == variance &&
            Example.Decode(summary.SampleVarianceX!.Value) == squares / (x.Length - 1) &&
            Example.Decode(summary.PopulationCovariance) == cross / x.Length &&
            Example.Decode(summary.MeanX) == meanX && Example.Decode(fit.Slope) == cross / squares &&
            Example.Decode(fit.ValueAtFirstX) == y[0], "Partitioned exact moments and affine fit.");
        var reverse = Statistics128.Summarize(wide.Reverse().ToArray(), wideY.Reverse().ToArray());
        var reversedFit = reverse.FitLine!.Value;
        Example.Require(reverse.MeanX == summary.MeanX && reverse.PopulationCovariance == summary.PopulationCovariance &&
            reversedFit.Slope == fit.Slope &&
            Example.Decode(reversedFit.ValueAtFirstX) == y[^1], "The fitted value follows the first x.");
        Example.Measure("DR128 input conversion", () => x.Select(f => f.To128()).ToArray(),
            values => Example.Decode(values[0]), x[0]);
        Example.Measure("DR128 moments creation", () =>
        {
            var moments = new ExactMoments();
            moments.AddRange(wide, wideY);
            return moments;
        }, moments => new Fraction(moments.Snapshot().SumX) / x.Length, meanX);
        Example.Measure("DR128 source to variance", () => Statistics128.PopulationVariance(x.Select(f => f.To128()).ToArray()),
            Example.Decode, variance);
        Example.Measure("Double naive variance", () => dx.Select(v => v * v).Average() - Math.Pow(dx.Average(), 2),
            Fraction.FromDouble, variance);
        Example.Measure("Double shifted two-pass", () => Across(dx, dx[0]), Fraction.FromDouble, variance);
        Example.Measure("Double shifted Welford", () => Welford(dx), Fraction.FromDouble, variance);
        Example.Measure("Double compensated two-pass", () =>
        {
            var shifted = dx.Select(value => value - dx[0]).ToArray();
            double average = Example.Neumaier(shifted) / shifted.Length;
            for (int i = 0; i < shifted.Length; i++)
            {
                double delta = shifted[i] - average;
                shifted[i] = delta * delta;
            }
            return Example.Neumaier(shifted) / shifted.Length;
        }, Fraction.FromDouble, variance);
        Example.Measure("Decimal shifted two-pass", () => Across(mx, mx[0]), Fraction.FromDecimal, variance);
        Example.Measure("DR64 stored variance", () => Statistics64.PopulationVariance(narrow), Example.Decode, variance, 32);
        Example.Measure("DR128 stored variance", () => Statistics128.PopulationVariance(wide), Example.Decode, variance);
        Example.Measure("DR128 fresh batch", () => Statistics128.Summarize(wide, wideY), s => Example.Decode(s.PopulationVarianceX), variance);
        Example.Measure("DR128 snapshot query", () => snapshot.ToStatistics128(), s => Example.Decode(s.PopulationVarianceX), variance);
        CheckPiDigits();
    }

    private static void CheckPiDigits()
    {
        var digits = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Statistics", "PiDigits.txt")).TrimEnd();
        Example.Require(digits.Length == 5000 && digits.All(c => c is >= '0' and <= '9'), "NIST PiDigits shape.");
        int[] values = digits.Select(c => c - '0').ToArray();
        var mean = new Fraction(values.Sum(), values.Length);
        var variance = values.Select(v => v - mean).Aggregate(Fraction.Zero, (sum, v) => sum + v * v) / (values.Length - 1);
        Example.Require(mean == new Fraction(45348, 10000) &&
            Math.Abs(Math.Sqrt(variance.ToDouble()) - 2.86733906028871) < 1e-14, "NIST certified mean and standard deviation.");
        var narrow = values.Select(x => DRNumber64.FromInt64(x)).ToArray();
        var wide = values.Select(x => DRNumber128.FromInt64(x)).ToArray();
        var doubles = values.Select(x => (double)x).ToArray();
        Console.WriteLine($"NIST PiDigits: exact mean={mean}; exact sample variance={variance}");
        Example.Measure("PiDigits Double variance", () => Across(doubles, doubles[0]) * values.Length / (values.Length - 1),
            Fraction.FromDouble, variance, 32);
        Example.Measure("PiDigits DR64 variance", () => Statistics64.SampleVariance(narrow), Example.Decode, variance, 32);
        Example.Measure("PiDigits DR128 variance", () => Statistics128.SampleVariance(wide), Example.Decode, variance, 32);
    }

    private static T Across<T>(T[] data, T offset) where T : INumber<T>
    {
        T sum = T.Zero;
        foreach (T value in data) sum += value - offset;
        T count = T.CreateChecked(data.Length);
        T mean = sum / count;
        T squares = T.Zero;
        foreach (T value in data)
        {
            T delta = (value - offset) - mean;
            squares += delta * delta;
        }
        return squares / count;
    }

    private static double Welford(double[] data)
    {
        double mean = 0, m2 = 0;
        for (int i = 0; i < data.Length; i++)
        {
            double shifted = data[i] - data[0];
            double difference = shifted - mean;
            mean += difference / (i + 1);
            m2 += difference * (shifted - mean);
        }
        return m2 / data.Length;
    }
}
