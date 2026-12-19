using System.Diagnostics;
using System.Globalization;
using DRNumber;

internal static class ResourceControlPanel
{
    internal static void Run(int width, int count, string shape, string mode)
    {
        if (width == 64) Run<DRNumber64>(count, shape, mode, DRNumber64.FromFraction,
            (state, x) => state.TryAdd(x), (state, x) => state.Add(x));
        else if (width == 128) Run<DRNumber128>(count, shape, mode, DRNumber128.FromFraction,
            (state, x) => state.TryAdd(x), (state, x) => state.Add(x));
        else throw new ArgumentOutOfRangeException(nameof(width));
    }

    private static void Run<T>(int count, string shape, string mode, Func<long, long, T> encode,
        Func<ControlledExactAccumulator, T, DRNumberOperationStatus> controlledAdd, Action<ExactAccumulator, T> add)
        where T : struct
    {
        var width = typeof(T) == typeof(DRNumber64) ? 64 : 128;
        // Bounded heterogeneous cases are intentionally small. Large cases use a common grid.
        if (count < 1 || count > 1_000_000 || shape == "changing" && count > 1024)
            throw new ArgumentOutOfRangeException(nameof(count));
        var process = Process.GetCurrentProcess();
        var before = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        var values = new T[count];
        for (int i = 0; i < count; i++)
        {
            int denominator = shape switch
            {
                "shared" => 1009,
                "repeated" => 3 + 2 * (i % 7),
                "changing" => 1009 + i * 6,
                "binary" => 256,
                "mixed" => i % 2 == 0 ? 256 : 1009,
                "integer" => 1,
                _ => throw new ArgumentException("Unknown shape.")
            };
            values[i] = encode(i % 11 - 5, denominator);
        }
        long prepareBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        double prepareNs = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
        var unrestricted = new ExactAccumulator();
        var limited = new ControlledExactAccumulator(new(mode == "strict" ? count / 2 : count,
            16384, 16384, 32768, 32768));
        // Warm up both update methods before timing a fresh stream.
        foreach (var value in values.AsSpan(0, Math.Min(count, 16))) { add(unrestricted, value); controlledAdd(limited, value); }
        unrestricted.Clear(); limited.Clear();
        var token = new CancellationToken(true);
        var status = DRNumberOperationStatus.Success;
        int accepted = 0;
        before = GC.GetAllocatedBytesForCurrentThread();
        start = Stopwatch.GetTimestamp();
        if (mode == "cancel") status = limited.TryAddRange(ReadOnlySpan<DRNumber64>.Empty, token).Status;
        else foreach (var value in values)
        {
            if (mode == "legacy") add(unrestricted, value);
            else status = controlledAdd(limited, value);
            if (status != DRNumberOperationStatus.Success) break;
            accepted++;
        }
        double updateNs = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
        long updateBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        start = Stopwatch.GetTimestamp();
        var (n, d) = mode == "legacy" ? unrestricted.ToFraction() : limited.ToFraction();
        double normalizeNs = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
        start = Stopwatch.GetTimestamp();
        string? word = null;
        if (status == DRNumberOperationStatus.Success)
            word = width == 64 ? DRNumber64.FromFraction(n, d).ToString("R") : DRNumber128.FromFraction(n, d).ToString("R");
        double encodeNs = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
        long heap = GC.GetTotalMemory(true);
        process.Refresh();
        Console.WriteLine(FormattableString.Invariant($"{width},{count},{shape},{mode},{status},{accepted},{prepareNs:F0},{prepareBytes},{count * (long)(width / 8)},{updateNs:F0},{updateBytes},{normalizeNs:F0},{encodeNs:F0},{System.Numerics.BigInteger.Abs(n).GetBitLength()},{d.GetBitLength()},{heap},{process.PeakWorkingSet64},{word}"));
        GC.KeepAlive(values); GC.KeepAlive(unrestricted); GC.KeepAlive(limited);
    }
}
