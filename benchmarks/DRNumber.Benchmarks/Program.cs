using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using DRNumber;

// A managed benchmark failure is a normal nonzero exit, not a native crash.
try { Run(args); }
catch (Exception exception)
{
    Console.Error.WriteLine(exception);
    Environment.ExitCode = 1;
}

static void Run(string[] args)
{
    if (args is ["--isolated-timing", var timingPanel, var timingScenario, var timingMethod])
    {
        IsolatedTiming.Run(timingPanel, timingScenario, timingMethod);
        return;
    }
    if (args is ["--application-expanded-audit"] or ["--application-expanded-memory"])
    {
        bool expandedMemory = args[0] == "--application-expanded-memory";
        Console.WriteLine(expandedMemory ? "task,method,retained_native_operand_bytes,prepared_native_allocation_bytes,prepared_native_peak_extra_bytes,complete_native_allocation_bytes,complete_native_peak_extra_bytes" :
            "task,method,active_operands,exact_operands,rounded_operands,unsupported_operands,reference,observed,exact_result,tolerance_1e_12,matches_encoder_for_source,absolute_error,relative_error,normalized_error,input_error,stored_to_result_error,operand_payload_bytes,status");
        foreach (string scenario in ApplicationPanel.ExpandedWorkloads)
        {
            var panel = new ApplicationPanel { Scenario = scenario };
            panel.Setup();
            try { if (expandedMemory) panel.NativeMemory(); else panel.Audit(); }
            finally { panel.CleanUp(); }
        }
        return;
    }
    if (args is ["--resource-heap", var heapWidth, var heapCount, var heapShape, var heapMode])
    {
        ResourceDiagnostics.RunHeap(int.Parse(heapWidth), int.Parse(heapCount), heapShape, heapMode);
        return;
    }
    if (args is ["--resource-diagnostics", var diagnosticWidth, var diagnosticCount, var diagnosticShape])
    {
        ResourceDiagnostics.Run(int.Parse(diagnosticWidth), int.Parse(diagnosticCount), diagnosticShape);
        return;
    }
    CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
    CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
    if (args is ["--resource-parse", var parseWidth, var parseScenario, var parseMode])
    {
        ResourceParsingPanel.Run(int.Parse(parseWidth), parseScenario, parseMode);
        return;
    }
    if (args is ["--resource-cancel", var cancelWidth])
    {
        ResourceParsingPanel.Cancellation(int.Parse(cancelWidth));
        return;
    }
    if (args is ["--resource-control", var resourceWidth, var resourceCount, var resourceShape, var resourceMode])
    {
        ResourceControlPanel.Run(int.Parse(resourceWidth), int.Parse(resourceCount), resourceShape, resourceMode);
        return;
    }

    if (args is ["--retained-operands", var method, var shape, var count])
    {
        RetainedOperands.Run(method, shape, int.Parse(count, CultureInfo.InvariantCulture));
        return;
    }

    if (args.Contains("--competitive-audit") || args.Contains("--competitive-memory"))
    {
        bool memory = args.Contains("--competitive-memory");
        Console.WriteLine(memory
            ? "task,method,prepared_native_allocation_bytes,prepared_native_peak_extra_bytes,complete_native_allocation_bytes,complete_native_peak_extra_bytes"
            : "task,method,input_count,preserved_inputs,exact_result,correctly_rounded_DR,relative_tolerance_1e_12,normalized_error,normalized_error_log2,retained_operand_payload_bytes,status");
        foreach (string scenario in CompetitiveCases.Names)
        {
            var panel = new WidthCompetitivePanel { Scenario = scenario };
            panel.Setup();
            try
            {
                if (memory) panel.AuditNativeMemory();
                else panel.Audit();
            }
            finally { panel.Cleanup(); }
        }
        return;
    }

    if (args.Contains("--application-audit") || args.Contains("--application-memory"))
    {
        bool memory = args.Contains("--application-memory");
        Console.WriteLine(memory
            ? "task,method,retained_native_operand_bytes,prepared_native_allocation_bytes,prepared_native_peak_extra_bytes,complete_native_allocation_bytes,complete_native_peak_extra_bytes"
            : "task,method,active_operands,exact_operands,rounded_operands,unsupported_operands,reference,observed,exact_result,tolerance_1e_12,matches_encoder_for_source,absolute_error,relative_error,normalized_error,input_error,stored_to_result_error,operand_payload_bytes,status");
        foreach (string scenario in ApplicationPanel.Workloads)
        {
            var panel = new ApplicationPanel { Scenario = scenario };
            panel.Setup();
            try
            {
                if (memory) panel.NativeMemory();
                else panel.Audit();
            }
            finally { panel.CleanUp(); }
        }
        return;
    }

    if (args.Contains("--identity"))
    {
        var library = typeof(DRNumber64).Assembly;
        string version = library.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        Console.WriteLine($"{Environment.Version},{version}");
        return;
    }

    if (args.Contains("--panel") || args.Contains("--verify") || args.Contains("--paths") || args.Contains("--profile"))
    {
        AppContext.SetSwitch("DRNumber.BigIntegerOnly", args.Contains("--big-integer-only"));
        RunPanel<DRNumber64, Ops64>(new Width64(), 64, args);
        RunPanel<DRNumber128, Ops128>(new Width128(), 128, args);
        return;
    }

    BenchmarkSwitcher.FromAssembly(typeof(Width64).Assembly).Run(args);
}

static void RunPanel<T, TOps>(Workloads<T, TOps> workload, int width, string[] arguments)
    where T : struct, ISpanFormattable, IEquatable<T>, IComparable<T>
    where TOps : struct, IOps<T>
{
    int profileMilliseconds = int.TryParse(Environment.GetEnvironmentVariable("DRN_PROFILE_MS"), out int duration)
        ? duration : 2000;
    foreach (var policy in Enum.GetValues<Rounding>())
    {
        workload.Policy = policy;
        workload.Setup();
        foreach (var method in workload.GetType().GetMethods()
                     .Where(m => m.IsDefined(typeof(BenchmarkAttribute))).OrderBy(m => m.Name))
        {
            var run = method.CreateDelegate<Func<UInt128>>(workload);
            var label = $"{width},{policy},{method.Name}";
            if (arguments.Contains("--verify"))
            {
                if (method.Name != nameof(Workloads<T, TOps>.Hash))
                    Console.WriteLine($"{label},{run():X}");
            }
            else if (arguments.Contains("--paths"))
            {
                Console.Error.WriteLine($"CASE {label}");
                AppContext.SetSwitch("DRNumber.ResearchTrace", true);
                _ = run();
                AppContext.SetSwitch("DRNumber.ResearchTrace", false);
            }
            else if (arguments.Contains("--profile"))
            {
                if (arguments.Contains(method.Name))
                {
                    long start = Stopwatch.GetTimestamp();
                    do { _ = Loop(run, 4096); }
                    while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < profileMilliseconds);
                }
            }
            else
            {
                _ = Loop(run, 1024);
                int iterations = 256;
                while (Time(run, iterations).Nanoseconds < 2_000_000 && iterations < (1 << 20))
                    iterations *= 2;

                // Warm the tiered implementation before collecting the five intervals.
                for (int warmup = 0; warmup < 3; warmup++)
                    _ = Time(run, iterations);
                for (int sample = 0; sample < 5; sample++)
                {
                    var measurement = Time(run, iterations);
                    Console.WriteLine($"{label},{sample},{measurement.Nanoseconds / iterations:F3}," +
                        $"{(double)measurement.Bytes / iterations:F2},{iterations},{measurement.Checksum:X}");
                }
            }
        }
    }
}

static (double Nanoseconds, long Bytes, UInt128 Checksum) Time(Func<UInt128> operation, int iterations)
{
    long before = GC.GetAllocatedBytesForCurrentThread();
    long start = Stopwatch.GetTimestamp();
    UInt128 checksum = Loop(operation, iterations);
    return (Stopwatch.GetElapsedTime(start).TotalNanoseconds,
        GC.GetAllocatedBytesForCurrentThread() - before, checksum);
}

[MethodImpl(MethodImplOptions.NoInlining)]
static UInt128 Loop(Func<UInt128> operation, int iterations)
{
    UInt128 checksum = 0;
    for (int index = 0; index < iterations; index++)
        checksum += operation();
    return checksum;
}
