using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using DRNumber;

internal static class IsolatedTiming
{
    internal static void Run(string panel, string scenario, string method)
    {
        if (panel == "competitive")
        {
            var workload = new WidthCompetitivePanel { Scenario = scenario };
            workload.Setup();
            try { Measure(workload, method); }
            finally { workload.Cleanup(); }
        }
        else if (panel == "application")
        {
            var workload = new ApplicationPanel { Scenario = scenario };
            workload.Setup();
            try { Measure(workload, method); }
            finally { workload.CleanUp(); }
        }
        else if (panel == "geometry") Measure(new GeometryTiming(scenario), method);
        else if (panel == "offset-statistics") Measure(new OffsetTiming(scenario), method);
        else throw new ArgumentException("Unknown panel.");
    }

    private static void Measure(object workload, string method)
    {
        var info = workload.GetType().GetMethod(method) ?? throw new ArgumentException("Unknown method.");
        if (!info.IsDefined(typeof(BenchmarkAttribute))) throw new ArgumentException("Not a benchmark method.");
        if (Environment.GetEnvironmentVariable("DRN_TRACE_ONCE") == "1")
        {
            AppContext.SetSwitch("DRNumber.ResearchTrace", true);
            _ = info.Invoke(workload, null);
            AppContext.SetSwitch("DRNumber.ResearchTrace", false);
            return;
        }
        typeof(IsolatedTiming).GetMethod(nameof(MeasureTyped), BindingFlags.Static | BindingFlags.NonPublic)!
            .MakeGenericMethod(info.ReturnType).Invoke(null, [info, workload]);
    }

    private static void MeasureTyped<T>(MethodInfo info, object workload)
    {
        var operation = info.CreateDelegate<Func<T>>(workload);
        int iterations = 1;
        _ = operation();
        while (iterations <= 131072 && Interval(operation, iterations).Ns < 2_000_000) iterations *= 2;
        for (int i = 0; i < 4; i++) _ = Interval(operation, iterations);
        for (int i = 0; i < 20; i++)
        {
            var (ns, bytes) = Interval(operation, iterations);
            Console.WriteLine(FormattableString.Invariant($"{i},{iterations},{ns / iterations:F3},{(double)bytes / iterations:F3}"));
        }
    }

    private static (double Ns, long Bytes) Interval<T>(Func<T> operation, int iterations)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        var result = Loop(operation, iterations);
        double elapsed = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(result);
        return (elapsed, allocated);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static T Loop<T>(Func<T> operation, int count)
    {
        T result = default!;
        for (int i = 0; i < count; i++) result = operation();
        return result;
    }

    private sealed class OffsetTiming
    {
        private readonly CompetitiveOperation operation;
        private readonly ExactRatio[] narrowX, narrowY, wideX, wideY;
        private readonly ExactRatio narrowResult, wideResult;

        internal OffsetTiming(string scenario)
        {
            var (op, x, y) = CompetitiveCases.Get(scenario);
            operation = op;
            var a = CompetitiveMath.Load<DRNumber64>(x);
            var b = CompetitiveMath.Load<DRNumber64>(y);
            var c = CompetitiveMath.Load<DRNumber128>(x);
            var d = CompetitiveMath.Load<DRNumber128>(y);
            narrowX = Array.ConvertAll(a, value => Ratio(value.AsFraction()));
            narrowY = Array.ConvertAll(b, value => Ratio(value.AsFraction()));
            wideX = Array.ConvertAll(c, value => Ratio(value.AsFraction()));
            wideY = Array.ConvertAll(d, value => Ratio(value.AsFraction()));
            narrowResult = Exact64(); wideResult = Exact128();
            if (Encode64().Bits != CompetitiveMath.Run(op, a, b).Bits || Encode128().Bits != CompetitiveMath.Run(op, c, d).Bits)
                throw new InvalidOperationException("Independent stored-operand statistics disagree.");
        }

        private static ExactRatio Ratio((System.Numerics.BigInteger N, System.Numerics.BigInteger D) value) => ExactRatio.Create(value.N, value.D);
        [Benchmark] public ExactRatio Exact64() => CompetitiveMath.Exact(operation, narrowX, narrowY);
        [Benchmark] public ExactRatio Exact128() => CompetitiveMath.Exact(operation, wideX, wideY);
        [Benchmark] public DRNumber64 Encode64() => DRNumber64.FromFraction(narrowResult.N, narrowResult.D);
        [Benchmark] public DRNumber128 Encode128() => DRNumber128.FromFraction(wideResult.N, wideResult.D);
    }

    private sealed class GeometryTiming
    {
        private readonly DRNumber64[] narrow;
        private readonly DRNumber128[] wide;

        internal GeometryTiming(string scenario)
        {
            long offset = scenario == "offset" ? 1_000_000_000 : 0;
            long[] coordinates = [offset, offset, offset + 10, offset, offset, offset + 10, offset + 2, offset + 2];
            if (scenario == "degenerate") coordinates = [offset, offset, offset + 10, offset + 10, offset + 20, offset + 20, offset + 5, offset + 5];
            narrow = Array.ConvertAll(coordinates, DRNumber64.FromInt64);
            wide = Array.ConvertAll(coordinates, DRNumber128.FromInt64);
            int expectedSign = scenario == "degenerate" ? 0 : 1;
            bool expectedOverlap = scenario == "degenerate";
            if (Orient64() != expectedSign || Orient128() != expectedSign || Circle64() != expectedSign || Circle128() != expectedSign || Segment64() != expectedOverlap || Segment128() != expectedOverlap)
                throw new InvalidOperationException("Geometry fixture disagreement.");
        }

        [Benchmark] public int Orient64() => Predicates.Orient2D(narrow[0], narrow[1], narrow[2], narrow[3], narrow[4], narrow[5]);
        [Benchmark] public int Orient128() => Predicates.Orient2D(wide[0], wide[1], wide[2], wide[3], wide[4], wide[5]);
        [Benchmark] public int Circle64() => Predicates.InCircle(narrow[0], narrow[1], narrow[2], narrow[3], narrow[4], narrow[5], narrow[6], narrow[7]);
        [Benchmark] public int Circle128() => Predicates.InCircle(wide[0], wide[1], wide[2], wide[3], wide[4], wide[5], wide[6], wide[7]);
        [Benchmark] public bool Segment64() => Predicates.SegmentsIntersect(narrow[0], narrow[1], narrow[2], narrow[3], narrow[4], narrow[5], narrow[6], narrow[7]);
        [Benchmark] public bool Segment128() => Predicates.SegmentsIntersect(wide[0], wide[1], wide[2], wide[3], wide[4], wide[5], wide[6], wide[7]);
    }
}
