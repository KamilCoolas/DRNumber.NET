using System.Runtime.CompilerServices;
using DRNumber;
using PeterO.Numbers;
using Rationals;

internal static class RetainedOperands
{
    internal static void Run(string method, string shape, int count)
    {
        if (count is < 1 or > 1_000_000) throw new ArgumentOutOfRangeException(nameof(count));
        bool shared = shape switch
        {
            "shared" => true,
            "heterogeneous" => false,
            _ => throw new ArgumentException("Choose shared or heterogeneous.", nameof(shape))
        };
        switch (method)
        {
            case "DR64":
                Measure(method, shape, count, static (n, d) => DRNumber64.FromFraction(n, d),
                    static value => ExactRatio.Create(value.AsFraction().N, value.AsFraction().D), shared);
                break;
            case "DR128":
                Measure(method, shape, count, static (n, d) => DRNumber128.FromFraction(n, d),
                    static value => ExactRatio.Create(value.AsFraction().N, value.AsFraction().D), shared);
                break;
            case "Rationals":
                Measure(method, shape, count, static (n, d) => new Rational(n, d),
                    static value => ExactRatio.Create(value.Numerator, value.Denominator), shared);
                break;
            case "ERational":
                Measure(method, shape, count, static (n, d) => ERational.Create(n, d),
                    static value => ExactRatio.Create(value.Numerator.ToInt32Checked(), value.Denominator.ToInt32Checked()), shared);
                break;
            case "BigInteger":
                Measure(method, shape, count, static (n, d) => ExactRatio.Create(n, d), static value => value, shared);
                break;
            default:
                throw new ArgumentException("Unknown operand type.", nameof(method));
        }
    }

    private static void Measure<T>(string method, string shape, int count, Func<int, int, T> convert,
        Func<T, ExactRatio> decode, bool shared)
    {
        // Warm both the conversion and the reference comparison before taking the baseline.
        _ = decode(convert(3, 1009));
        _ = GC.GetTotalMemory(forceFullCollection: true);
        long baseline = GC.GetTotalMemory(forceFullCollection: true);
        long start = GC.GetAllocatedBytesForCurrentThread();
        var values = new T[count];
        long arrayBytes = GC.GetAllocatedBytesForCurrentThread() - start;
        for (int i = 0; i < count; i++)
        {
            int numerator = 1 + i % 127;
            int denominator = shared ? 1009 : 1009 + i * 2;
            values[i] = convert(numerator, denominator);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        long retained = GC.GetTotalMemory(forceFullCollection: true) - baseline;
        for (int i = 0; i < count; i++)
        {
            var expected = ExactRatio.Create(1 + i % 127, shared ? 1009 : 1009 + i * 2);
            if (decode(values[i]) != expected) throw new InvalidOperationException($"Mismatch at operand {i}.");
        }
        GC.KeepAlive(values);
        Console.WriteLine($"{method},{shape},{count},{(long)Unsafe.SizeOf<T>() * count},{arrayBytes},{allocated},{retained}");
    }
}
