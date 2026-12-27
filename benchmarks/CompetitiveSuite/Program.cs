using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using DRNumber;
using PeterO.Numbers;
using Rationals;
using System.Globalization;
using System.Numerics;

if (args is ["check-scalar"]) { Operators.Validate(); return; }
if (args is ["phases"]) { PhasePanel.Run(); return; }
if (args is ["extended"]) { PhasePanel.Extended(); return; }
if (args is ["trace"]) { PhasePanel.Trace(); return; }
if (args is ["audit"]) { StreamAudit.Run(); return; }
if (args.Length == 1 && args[0] == "verify")
{
    Verification.Run();
    return;
}

BenchmarkSwitcher.FromTypes([typeof(Operators)]).Run(args);

public static class Verification
{
    public static void Run()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        string? header = Console.ReadLine();
        if (header != "family,split,index,a,b,c,d,DR64,DR128")
            throw new InvalidDataException("Expected census.py --fixtures input");
        Console.WriteLine("family,split,index,width,policy,op,status,n,d");
        int rows = 0;
        while (Console.ReadLine() is { } line)
        {
            string[] fields = line.Split(',');
            var a = BigInteger.Parse(fields[3]);
            var b = BigInteger.Parse(fields[4]);
            var c = BigInteger.Parse(fields[5]);
            var d = BigInteger.Parse(fields[6]);
            if (DRNumber64.TryFromFractionExact(a, b, out _) != (fields[7] == "1") ||
                DRNumber128.TryFromFractionExact(a, b, out _) != (fields[8] == "1"))
                throw new InvalidDataException($"Representation mismatch at {fields[0]}/{fields[1]}/{fields[2]}");
            string id = string.Join(",", fields, 0, 3);
            foreach (var policy in new[] { Rounding.Binary, Rounding.BestFraction })
            {
                Evaluate<DRNumber64>(id, 64, policy, a, b, c, d, DRNumber64.FromFraction,
                    DRNumber64.Add, DRNumber64.Subtract, DRNumber64.Multiply, DRNumber64.Divide, x => x.AsFraction());
                Evaluate<DRNumber128>(id, 128, policy, a, b, c, d, DRNumber128.FromFraction,
                    DRNumber128.Add, DRNumber128.Subtract, DRNumber128.Multiply, DRNumber128.Divide, x => x.AsFraction());
            }
            rows++;
        }
        if (rows == 0) throw new InvalidDataException("No fixtures");
    }

    private static void Evaluate<T>(string id, int width, Rounding policy,
        BigInteger a, BigInteger b, BigInteger c, BigInteger d,
        Func<BigInteger, BigInteger, Rounding, T> create,
        Func<T, T, Rounding, T> add, Func<T, T, Rounding, T> subtract,
        Func<T, T, Rounding, T> multiply, Func<T, T, Rounding, T> divide,
        Func<T, (BigInteger N, BigInteger D)> decode)
    {
        T x = default!, y = default!;
        bool first = false, both = false;
        try
        {
            x = create(a, b, policy);
            first = true;
            y = create(c, d, policy);
            both = true;
        }
        catch (OverflowException) { }
        foreach (var op in new[] { "input", "add", "subtract", "multiply", "divide" })
        {
            string key = $"{id},{width},{policy},{op}";
            if (!first || (op != "input" && !both))
            {
                Console.WriteLine($"{key},input_overflow,,");
                continue;
            }
            try
            {
                T value = op switch
                {
                    "input" => x,
                    "add" => add(x, y, policy),
                    "subtract" => subtract(x, y, policy),
                    "multiply" => multiply(x, y, policy),
                    _ => divide(x, y, policy)
                };
                var (n, denominator) = decode(value);
                Console.WriteLine($"{key},ok,{n},{denominator}");
            }
            catch (OverflowException) { Console.WriteLine($"{key},result_overflow,,"); }
            catch (DivideByZeroException) { Console.WriteLine($"{key},rounded_divisor_zero,,"); }
        }
    }
}

// One store per result. All arrays are allocated outside the timed loops.
[MemoryDiagnoser]
public partial class Operators
{
    private const int N = 256;
    [Params("Integer", "Dyadic", "Shared", "Small", "Repeated", "Large", "Decimal", "Mixed")]
    public string Shape { get; set; } = "";
    [Params("Create", "Add", "Subtract", "Multiply", "Divide")]
    public string Operation { get; set; } = "";
    private readonly (int A, int B)[] raw = new (int, int)[2 * N];
    private readonly double[] doubles = new double[3 * N];
    private readonly decimal[] decimals = new decimal[3 * N];
    private readonly DRNumber64[] small = new DRNumber64[3 * N];
    private readonly DRNumber128[] wide = new DRNumber128[3 * N];
    private readonly Rational[] rationals = new Rational[3 * N];
    private readonly ERational[] peter = new ERational[3 * N];

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(20261226);
        for (int i = 0; i < raw.Length; i++)
        {
            int a = random.Next(1, Shape == "Large" ? 1 << 27 : 10001);
            if (random.Next(2) == 1) a = -a;
            int b = Shape switch
            {
                "Integer" => 1,
                "Dyadic" => 1 << random.Next(1, 21),
                "Shared" => 1009,
                "Small" => random.Next(2, 10001),
                "Repeated" => new[] { 7, 11, 23, 1009 }[random.Next(4)],
                "Large" => random.Next(1 << 25, 1 << 27),
                "Decimal" => 10000,
                "Mixed" => random.Next(2) == 0 ? 1 << random.Next(1, 21) : random.Next(2, 10001),
                _ => throw new InvalidOperationException()
            };
            raw[i] = (a, b);
            doubles[i] = (double)a / b;
            decimals[i] = (decimal)a / b;
            small[i] = DRNumber64.FromFraction((long)a, b);
            wide[i] = DRNumber128.FromFraction((long)a, b);
            rationals[i] = new Rational(a, b);
            peter[i] = ERational.Create(a, b);
        }
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = N)]
    public double[] Double() => Run<double, DoubleOps>(doubles);
    [Benchmark(OperationsPerInvoke = N)]
    public decimal[] Decimal() => Run<decimal, DecimalOps>(decimals);
    [Benchmark(OperationsPerInvoke = N)]
    public DRNumber64[] DR64Best() => Run<DRNumber64, Best64>(small);
    [Benchmark(OperationsPerInvoke = N)]
    public DRNumber64[] DR64Binary() => Run<DRNumber64, Binary64>(small);
    [Benchmark(OperationsPerInvoke = N)]
    public DRNumber128[] DR128Best() => Run<DRNumber128, Best128>(wide);
    [Benchmark(OperationsPerInvoke = N)]
    public DRNumber128[] DR128Binary() => Run<DRNumber128, Binary128>(wide);
    [Benchmark(OperationsPerInvoke = N)]
    public Rational[] RationalsRaw() => Run<Rational, RatioOps>(rationals);
    [Benchmark(OperationsPerInvoke = N)]
    public ERational[] PeterRaw() => Run<ERational, PeterOps>(peter);

    private T[] Run<T, TOp>(T[] data) where TOp : struct, IOperations<T>
    {
        switch (Operation)
        {
            case "Create":
                for (int i = 0; i < N; i++) data[2 * N + i] = TOp.Create(raw[i].A, raw[i].B);
                break;
            case "Add":
                for (int i = 0; i < N; i++) data[2 * N + i] = TOp.Add(data[i], data[N + i]);
                break;
            case "Subtract":
                for (int i = 0; i < N; i++) data[2 * N + i] = TOp.Subtract(data[i], data[N + i]);
                break;
            case "Multiply":
                for (int i = 0; i < N; i++) data[2 * N + i] = TOp.Multiply(data[i], data[N + i]);
                break;
            case "Divide":
                for (int i = 0; i < N; i++) data[2 * N + i] = TOp.Divide(data[i], data[N + i]);
                break;
            default: throw new InvalidOperationException();
        }
        return data;
    }
}

internal interface IOperations<T>
{
    static abstract T Create(int a, int b);
    static abstract T Add(T a, T b);
    static abstract T Subtract(T a, T b);
    static abstract T Multiply(T a, T b);
    static abstract T Divide(T a, T b);
}

internal readonly struct DoubleOps : IOperations<double>
{
    public static double Create(int a, int b) => (double)a / b;
    public static double Add(double a, double b) => a + b;
    public static double Subtract(double a, double b) => a - b;
    public static double Multiply(double a, double b) => a * b;
    public static double Divide(double a, double b) => a / b;
}

internal readonly struct DecimalOps : IOperations<decimal>
{
    public static decimal Create(int a, int b) => (decimal)a / b;
    public static decimal Add(decimal a, decimal b) => a + b;
    public static decimal Subtract(decimal a, decimal b) => a - b;
    public static decimal Multiply(decimal a, decimal b) => a * b;
    public static decimal Divide(decimal a, decimal b) => a / b;
}

internal readonly struct RatioOps : IOperations<Rational>
{
    public static Rational Create(int a, int b) => new Rational(a, b);
    public static Rational Add(Rational a, Rational b) => a + b;
    public static Rational Subtract(Rational a, Rational b) => a - b;
    public static Rational Multiply(Rational a, Rational b) => a * b;
    public static Rational Divide(Rational a, Rational b) => a / b;
}

internal readonly struct PeterOps : IOperations<ERational>
{
    public static ERational Create(int a, int b) => ERational.Create(a, b);
    public static ERational Add(ERational a, ERational b) => a.Add(b);
    public static ERational Subtract(ERational a, ERational b) => a.Subtract(b);
    public static ERational Multiply(ERational a, ERational b) => a.Multiply(b);
    public static ERational Divide(ERational a, ERational b) => a.Divide(b);
}

internal readonly struct Best64 : IOperations<DRNumber64>
{
    public static DRNumber64 Create(int a, int b) => DRNumber64.FromFraction((long)a, b, Rounding.BestFraction);
    public static DRNumber64 Add(DRNumber64 a, DRNumber64 b) => DRNumber64.Add(a, b, Rounding.BestFraction);
    public static DRNumber64 Subtract(DRNumber64 a, DRNumber64 b) => DRNumber64.Subtract(a, b, Rounding.BestFraction);
    public static DRNumber64 Multiply(DRNumber64 a, DRNumber64 b) => DRNumber64.Multiply(a, b, Rounding.BestFraction);
    public static DRNumber64 Divide(DRNumber64 a, DRNumber64 b) => DRNumber64.Divide(a, b, Rounding.BestFraction);
}

internal readonly struct Best128 : IOperations<DRNumber128>
{
    public static DRNumber128 Create(int a, int b) => DRNumber128.FromFraction((long)a, b, Rounding.BestFraction);
    public static DRNumber128 Add(DRNumber128 a, DRNumber128 b) => DRNumber128.Add(a, b, Rounding.BestFraction);
    public static DRNumber128 Subtract(DRNumber128 a, DRNumber128 b) => DRNumber128.Subtract(a, b, Rounding.BestFraction);
    public static DRNumber128 Multiply(DRNumber128 a, DRNumber128 b) => DRNumber128.Multiply(a, b, Rounding.BestFraction);
    public static DRNumber128 Divide(DRNumber128 a, DRNumber128 b) => DRNumber128.Divide(a, b, Rounding.BestFraction);
}

internal readonly struct Binary64 : IOperations<DRNumber64>
{
    public static DRNumber64 Create(int a, int b) => DRNumber64.FromFraction((long)a, b, Rounding.Binary);
    public static DRNumber64 Add(DRNumber64 a, DRNumber64 b) => DRNumber64.Add(a, b, Rounding.Binary);
    public static DRNumber64 Subtract(DRNumber64 a, DRNumber64 b) => DRNumber64.Subtract(a, b, Rounding.Binary);
    public static DRNumber64 Multiply(DRNumber64 a, DRNumber64 b) => DRNumber64.Multiply(a, b, Rounding.Binary);
    public static DRNumber64 Divide(DRNumber64 a, DRNumber64 b) => DRNumber64.Divide(a, b, Rounding.Binary);
}

internal readonly struct Binary128 : IOperations<DRNumber128>
{
    public static DRNumber128 Create(int a, int b) => DRNumber128.FromFraction((long)a, b, Rounding.Binary);
    public static DRNumber128 Add(DRNumber128 a, DRNumber128 b) => DRNumber128.Add(a, b, Rounding.Binary);
    public static DRNumber128 Subtract(DRNumber128 a, DRNumber128 b) => DRNumber128.Subtract(a, b, Rounding.Binary);
    public static DRNumber128 Multiply(DRNumber128 a, DRNumber128 b) => DRNumber128.Multiply(a, b, Rounding.Binary);
    public static DRNumber128 Divide(DRNumber128 a, DRNumber128 b) => DRNumber128.Divide(a, b, Rounding.Binary);
}
