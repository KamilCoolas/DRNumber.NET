public partial class Operators
{
    private string method = "";
    private long warmMs;
    private static string Digest(byte[] bytes) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));

    private void Prepare(string target, Func<Array> invoke)
    {
        method = target;
        Setup();
        if (Environment.GetEnvironmentVariable("REVIEW_WARM") != "1") return;
        bool confirm = Environment.GetEnvironmentVariable("REVIEW_CONFIRM") == "1";
        var clock = System.Diagnostics.Stopwatch.StartNew();
        do { GC.KeepAlive(invoke()); } while (clock.ElapsedMilliseconds < (confirm ? 6000 : 1200));
        warmMs = clock.ElapsedMilliseconds;
        if (confirm) Thread.Sleep(250);
    }

    [GlobalCleanup]
    public void Report()
    {
        string dll = typeof(DRNumber128).Assembly.Location;
        var cpu = File.ReadLines("/proc/self/status").Single(x => x.StartsWith("Cpus_allowed_list:")).Split(':')[1].Trim();
        string inputs = string.Join(",", raw.Select(x => $"{x.A}/{x.B}"));
        string words = string.Join(",", method.StartsWith("DR128")
            ? wide.Skip(2 * N).Select(x => x.Bits.ToString("X32"))
            : small.Skip(2 * N).Select(x => x.Bits.ToString("X16")));
        string Hash(string s) => Digest(System.Text.Encoding.UTF8.GetBytes(s));
        var process = System.Diagnostics.Process.GetCurrentProcess();
        Console.WriteLine($"REVIEW {method} {Shape} {Operation} {cpu} {process.BasePriority} {warmMs} {Hash(inputs)} {Hash(words)} {Digest(File.ReadAllBytes(dll))} {dll}");
    }

    internal static void Startup()
    {
        var o = new Operators { Shape = "Dyadic", Operation = "Divide", method = "DR128Binary" };
        o.Setup();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 351; i++)
        {
            long start = clock.ElapsedTicks;
            int n = 0;
            do
            {
                GC.KeepAlive(o.DR128Binary());
                n++;
            } while (i > 0 && clock.ElapsedTicks - start < System.Diagnostics.Stopwatch.Frequency / 50);
            long stop = clock.ElapsedTicks;
            Console.WriteLine($"{i},{n * N},{(stop - start) * 1e9 / System.Diagnostics.Stopwatch.Frequency}");
        }
        o.Report();
    }
}
