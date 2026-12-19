using System.Diagnostics;
using System.Globalization;
using DRNumber;

internal static class ResourceParsingPanel
{
    internal static void Run(int width, string scenario, string mode)
    {
        string text = scenario switch
        {
            "short" => "17/31",
            "decimal" => "123.456e-10",
            "long" => new string('7', 256) + "/" + new string('9', 257),
            "oversized" => new string('1', 100_000),
            "exponent" => "1e" + new string('9', 2000),
            _ => throw new ArgumentException("Unknown parsing scenario.")
        };
        byte[] utf8 = System.Text.Encoding.UTF8.GetBytes(text);
        var limits = mode == "strict" ? new DRNumberParseLimits(32, 16, 16, 16, 20, 128, 20000) :
            new DRNumberParseLimits(4096, 1024, 1024, 1024, 5000, 30000, 1_000_000_000);
        var token = new CancellationToken(mode == "cancel");
        if (mode == "legacy" && scenario is "oversized" or "exponent") throw new ArgumentException("Unsafe unbounded case");
        var status = DRNumberOperationStatus.Success;
        UInt128 bits = 0;
        void Parse()
        {
            if (width == 64)
            {
                DRNumber64 value;
                status = mode == "legacy" ?
                    DRNumber64.TryParse(utf8, CultureInfo.InvariantCulture, out value) ? DRNumberOperationStatus.Success : DRNumberOperationStatus.InvalidInput :
                    DRNumber64.TryParseBounded(utf8, limits, Rounding.BestFraction, out value, token);
                bits = value.Bits;
            }
            else
            {
                DRNumber128 value;
                status = mode == "legacy" ?
                    DRNumber128.TryParse(utf8, CultureInfo.InvariantCulture, out value) ? DRNumberOperationStatus.Success : DRNumberOperationStatus.InvalidInput :
                    DRNumber128.TryParseBounded(utf8, limits, Rounding.BestFraction, out value, token);
                bits = value.Bits;
            }
        }
        int iterations = scenario == "long" ? 16 : 1024;
        for (int i = 0; i < 16; i++) Parse();
        long before = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < iterations; i++) Parse();
        double ns = Stopwatch.GetElapsedTime(start).TotalNanoseconds / iterations;
        double bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / (double)iterations;
        Console.WriteLine(FormattableString.Invariant($"{width},{scenario},{mode},{status},{text.Length},{iterations},{ns:F2},{bytes:F2},{bits:X}"));
    }

    internal static void Cancellation(int width)
    {
        var state = new ControlledExactAccumulator(new(1_000_000, 256, 256, 512, 512));
        var a = new DRNumber64[1_000_000];
        var b = new DRNumber128[1_000_000];
        if (width == 64) Array.Fill(a, DRNumber64.One); else Array.Fill(b, DRNumber128.One);
        using var source = new CancellationTokenSource();
        long timestamp = 0;
        using var registration = source.Token.Register(() => Interlocked.Exchange(ref timestamp, Stopwatch.GetTimestamp()));
        long before = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        source.CancelAfter(5);
        var result = width == 64 ? state.TryAddRange(a, source.Token) : state.TryAddRange(b, source.Token);
        long end = Stopwatch.GetTimestamp();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        long signal = Interlocked.Read(ref timestamp);
        double observedNs = signal == 0 || signal > end ? -1 : Stopwatch.GetElapsedTime(signal, end).TotalNanoseconds;
        if (state.Count != result.Processed || state.ToFraction() != (result.Processed, 1))
            throw new InvalidOperationException("Cancelled state differs from the accepted prefix.");
        Console.WriteLine(FormattableString.Invariant($"{width},{result.Status},{result.Processed},{Stopwatch.GetElapsedTime(start, end).TotalNanoseconds:F0},{observedNs:F0},{allocated}"));
    }
}
