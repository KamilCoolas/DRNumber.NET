using System.Diagnostics;
using System.Globalization;
using DRNumber.Examples;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var applications = new (string Name, Action Run)[]
{
    ("Engineering", Engineering.Run), ("Finance", Finance.Run), ("Statistics", Statistics.Run),
    ("Geometry", Geometry.Run), ("DataProcessing", () => DataProcessing.Run(args.Contains("--scale"))),
    ("ScientificComputing", ScientificComputing.Run),
    ("SafeNumericalApi", Reliability.SafeNumericalApi), ("MemoryBoundedBatch", Reliability.MemoryBoundedBatch),
    ("ParallelExactStatistics", Reliability.ParallelExactStatistics), ("PrecisionAndMemory", Reliability.PrecisionAndMemory)
};
var selected = applications.Where(x => args.Length == 0 || args.Contains(x.Name, StringComparer.OrdinalIgnoreCase) ||
    args.All(argument => argument == "--scale")).ToArray();
if (selected.Length == 0)
{
    Console.Error.WriteLine("Choose " + string.Join(", ", applications.Select(x => x.Name)) + ".");
    return 2;
}

foreach (var application in selected)
{
    Console.WriteLine($"\n[{application.Name}]");
    application.Run();
}
return 0;

namespace DRNumber.Examples
{
    internal static class Example
    {
        internal static void Measure<T>(string label, Func<T> calculate, Func<T, Fraction> decode,
            Fraction reference, int iterations = 256)
        {
            try
            {
                var value = calculate();
                var observed = decode(value);
                var error = (observed - reference).Abs();
                long allocated = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < iterations; i++) value = calculate();
                double elapsed = Stopwatch.GetElapsedTime(start).TotalNanoseconds / iterations;
                double bytes = (GC.GetAllocatedBytesForCurrentThread() - allocated) / (double)iterations;
                GC.KeepAlive(value);
                Console.WriteLine($"{label,-26} value={Compact(observed)} absolute_error={Compact(error)} " +
                    $"relative_error={(reference.N.IsZero ? "undefined" : Compact(error / reference.Abs()))} " +
                    $"normalized_error={Compact(error / (reference.Abs().CompareTo(1) > 0 ? reference.Abs() : Fraction.One))} " +
                    $"ns/task={elapsed:F1} managed_B/task={bytes:F1}");
            }
            catch (OverflowException)
            {
                Console.WriteLine($"{label,-26} unsupported: overflow or nonfinite result");
            }
        }

        internal static string Compact(Fraction value)
        {
            string text = value.ToString();
            return text.Length <= 120 ? text :
                $"[{value.N.GetBitLength()} numerator bits/{value.D.GetBitLength()} denominator bits; " +
                $"log2(abs)={BigIntegerLog(value):F6}]";
        }

        private static double BigIntegerLog(Fraction value) =>
            System.Numerics.BigInteger.Log(System.Numerics.BigInteger.Abs(value.N), 2) -
            System.Numerics.BigInteger.Log(value.D, 2);

        internal static Fraction Identity(Fraction value) => value;
        internal static Fraction Decode(DRNumber64 value) => new(value.AsFraction());
        internal static Fraction Decode(DRNumber128 value) => new(value.AsFraction());

        internal static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        internal static double Neumaier(ReadOnlySpan<double> data)
        {
            double total = 0, correction = 0;
            foreach (double value in data)
            {
                double next = total + value;
                correction += Math.Abs(total) >= Math.Abs(value) ? (total - next) + value : (value - next) + total;
                total = next;
            }
            return total + correction;
        }
    }
}
