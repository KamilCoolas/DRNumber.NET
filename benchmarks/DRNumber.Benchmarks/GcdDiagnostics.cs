using System.Numerics;
using System.Reflection;
using BenchmarkDotNet.Attributes;
using DRNumber;

[MemoryDiagnoser]
public class GcdDiagnostics
{
    private const int PairCount = 8;
    private static readonly Func<UInt128, UInt128, UInt128> Current =
        typeof(DRNumber64).Assembly.GetType("DRNumber.FixedWidth", throwOnError: true)!
            .GetMethod("Gcd", BindingFlags.Static | BindingFlags.NonPublic)!
            .CreateDelegate<Func<UInt128, UInt128, UInt128>>();
    private (UInt128 Left, UInt128 Right)[] pairs = [];

    [Params("compact", "fields28", "fields58", "products116")]
    public string Shape { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        ulong limit28 = (1UL << 28) - 1, limit58 = (1UL << 58) - 1;
        pairs = Shape switch
        {
            "compact" => [(1, 15), (5, 3), (3, 2), (5, 17), (18, 17), (15, 15), (11, 33), (10, 21)],
            "fields28" => Fields(limit28),
            "fields58" => Fields(limit58),
            _ => Fields(limit58).Select(pair => (pair.Item1 * (limit58 - 70), pair.Item2 * (limit58 - 80))).ToArray()
        };

        foreach (var (a, b) in pairs)
        {
            UInt128 expected = (UInt128)BigInteger.GreatestCommonDivisor((BigInteger)a, (BigInteger)b);
            if (Current(a, b) != expected || Euclid(a, b) != expected || SmallEuclid(a, b) != expected ||
                Binary(a, b) != expected)
                throw new InvalidOperationException($"GCD mismatch for {a}/{b}");
        }
    }

    private static (UInt128, UInt128)[] Fields(ulong limit) =>
        [(limit - 2, limit - 2), (limit - 24, limit - 38), (limit - 70, limit - 80),
         (limit - 2, 5), (limit - 2, 17), (limit - 2, limit), (limit - 6, 11), (limit / 3, limit)];

    [Benchmark(Baseline = true, OperationsPerInvoke = PairCount)]
    public UInt128 Incumbent() => Run(Current);

    [Benchmark(OperationsPerInvoke = PairCount)]
    public UInt128 Euclidean() => Run(Euclid);

    [Benchmark(OperationsPerInvoke = PairCount)]
    public UInt128 SpecializedEuclidean() => Run(SmallEuclid);

    [Benchmark(OperationsPerInvoke = PairCount)]
    public UInt128 Binary128() => Run(Binary);

    private UInt128 Run(Func<UInt128, UInt128, UInt128> gcd)
    {
        UInt128 sum = 0;
        foreach (var (a, b) in pairs)
            sum += gcd(a, b);
        return sum;
    }

    private static UInt128 Euclid(UInt128 a, UInt128 b)
    {
        while (b != 0)
            (a, b) = (b, a % b);
        return a;
    }

    private static UInt128 SmallEuclid(UInt128 a, UInt128 b)
    {
        if ((a | b) > ulong.MaxValue)
            return Euclid(a, b);
        ulong x = (ulong)a, y = (ulong)b;
        if ((x | y) <= uint.MaxValue)
        {
            uint p = (uint)x, q = (uint)y;
            while (q != 0)
                (p, q) = (q, p % q);
            return p;
        }

        while (y != 0)
            (x, y) = (y, x % y);
        return x;
    }

    private static UInt128 Binary(UInt128 a, UInt128 b)
    {
        if (a == b || b == 0) return a;
        if (a == 0) return b;
        if (a == 1 || b == 1) return 1;
        int common = (int)UInt128.TrailingZeroCount(a | b);
        a >>= (int)UInt128.TrailingZeroCount(a);
        do
        {
            b >>= (int)UInt128.TrailingZeroCount(b);
            if (a > b) (a, b) = (b, a);
            b -= a;
        } while (b != 0 && a != 1);
        return a << common;
    }
}
