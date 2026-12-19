namespace DRNumber.Examples;

internal static class Reliability
{
    internal static void SafeNumericalApi()
    {
        var limits = new DRNumberParseLimits(32, 12, 12, 12, 20, 128, 20_000);
        foreach (string input in new[] { "1/7", "1/0", "1e1000", new string('1', 33) })
        {
            var status = DRNumber128.TryParseBounded(input, limits, Rounding.Binary, out var result);
            Console.WriteLine(status == DRNumberOperationStatus.Success ? $"{status}: {result}" : status.ToString());
        }
    }

    internal static void MemoryBoundedBatch()
    {
        var state = new ControlledExactAccumulator(new(3, 64, 64, 128, 128));
        DRNumber64[] values = [DRNumber64.FromFraction(1, 7), DRNumber64.One, DRNumber64.One, DRNumber64.One];
        var outcome = state.TryAddRange(values);
        Console.WriteLine($"{outcome.Status}: committed {outcome.Processed} of {values.Length}; {state.StateBits} logical bits");
        Example.Require(outcome.Processed == 3 && state.Count == 3, "Accepted prefix");
        state.Clear();
    }

    internal static void ParallelExactStatistics()
    {
        using var cancellation = new CancellationTokenSource();
        var limits = new ExactResourceLimits(100, 256, 256, 512, 2048);
        var parts = new ControlledExactMoments[4];
        Parallel.For(0, parts.Length, new ParallelOptions { CancellationToken = cancellation.Token }, i =>
        {
            var part = new ControlledExactMoments(limits);
            DRNumber128[] data = [DRNumber128.FromFraction(i + 1, 7), DRNumber128.FromFraction(i + 2, 7)];
            var result = part.TryAddRange(data, data, cancellation.Token);
            Example.Require(result.Status == DRNumberOperationStatus.Success, $"Partition {i}: {result.Status}");
            parts[i] = part;
        });
        var total = new ControlledExactMoments(limits);
        foreach (var part in parts)
            Example.Require(total.TryMerge(part, cancellation.Token) == DRNumberOperationStatus.Success, "Merge budget");
        Console.WriteLine($"{total.Count} pairs; mean = {total.Snapshot().ToStatistics128().MeanX}");
    }

    internal static void PrecisionAndMemory()
    {
        Fraction[] data = [new(1, 7), new(1, 3), new(-1, 7)];
        var total = data.Aggregate(Fraction.Zero, (a, b) => a + b);
        var a = data.Select(x => x.ToDouble()).ToArray();
        var b = data.Select(x => x.ToDecimal()).ToArray();
        var c = data.Select(x => x.To64(Rounding.BestFraction)).ToArray();
        var d = data.Select(x => x.To128(Rounding.BestFraction)).ToArray();
        var e = data.Select(ThirdParty.ToRational).ToArray();
        var f = data.Select(ThirdParty.ToPeter).ToArray();
        Console.WriteLine($"Fixed payload bytes: double={a.Length * 8}, decimal={b.Length * 16}, DR64={c.Length * 8}, DR128={d.Length * 16}");
        Example.Measure("double", () => a.Sum(), Fraction.FromDouble, total);
        Example.Measure("decimal", () => b.Sum(), Fraction.FromDecimal, total);
        Example.Measure("DR64", () => DRNumber64.Sum(c), Example.Decode, total);
        Example.Measure("DR128", () => DRNumber128.Sum(d), Example.Decode, total);
        Example.Measure("Rationals", () => e.Aggregate((x, y) => x + y), ThirdParty.Decode, total);
        Example.Measure("ERational", () => f.Aggregate((x, y) => x.Add(y)), ThirdParty.Decode, total);
        Console.WriteLine("Arbitrary-precision operands and exact working totals have variable allocation and retained sizes.");
    }
}
