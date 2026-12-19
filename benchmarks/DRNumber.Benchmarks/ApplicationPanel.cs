using System.Numerics;
using BenchmarkDotNet.Attributes;
using DRNumber;
using PeterO.Numbers;
using Rationals;

[MemoryDiagnoser]
public class ApplicationPanel
{
    internal static readonly string[] Workloads = ["shared-sum", "changing-sum"];
    internal static readonly string[] ExpandedWorkloads = ["shared-1024", "repeated-64", "changing-64", "binary-256", "mixed-64", "integer-1024"];
    private const CompetitiveOperation Sum = CompetitiveOperation.Sum;
    private CompetitiveOperand[] source = [];
    private double[] binary = [];
    private decimal[] dec = [];
    private DRNumber64[] narrow = [];
    private DRNumber128[] wide = [];
    private ExactRatio[] managed = [];
    private Rational[] rationals = [];
    private ERational[] peter = [];
    private nint gmp, quad;

    [Params("shared-sum", "changing-sum")]
    public string Scenario { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        if (ExpandedWorkloads.Contains(Scenario))
        {
            var parts = Scenario.Split('-');
            int count = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
            source = Enumerable.Range(0, count).Select(i => new CompetitiveOperand(i % 11 - 5, parts[0] switch
            {
                "shared" => 1009,
                "repeated" => 3 + 2 * (i % 7),
                "changing" => 1009 + i * 6,
                "binary" => 256,
                "mixed" => i % 2 == 0 ? 256 : 1009,
                "integer" => 1,
                _ => throw new ArgumentException("Unknown shape.")
            })).ToArray();
        }
        else (_, source, _) = CompetitiveCases.Get(Scenario);
        binary = CompetitiveMath.Load<double>(source);
        dec = CompetitiveMath.Load<decimal>(source);
        narrow = CompetitiveMath.Load<DRNumber64>(source);
        wide = CompetitiveMath.Load<DRNumber128>(source);
        managed = Array.ConvertAll(source, x => x.Ratio);
        rationals = Array.ConvertAll(source, LoadRational);
        peter = Array.ConvertAll(source, LoadPeter);
        CompetitiveNative.Initialize();
        gmp = CompetitiveNative.Prepare(source, null, source.Length, Sum, 0);
        quad = CompetitiveNative.Prepare(source, null, source.Length, Sum, 1);
    }

    [GlobalCleanup]
    public void CleanUp()
    {
        CompetitiveNative.Release(gmp);
        CompetitiveNative.Release(quad);
    }

    private static Rational LoadRational(CompetitiveOperand x) => new(x.N, x.D);
    private static ERational LoadPeter(CompetitiveOperand x) => ERational.Create(x.N, x.D);

    private static Rational ReduceRationals(ReadOnlySpan<Rational> values)
    {
        Rational sum = Rational.Zero;
        foreach (var value in values)
            sum = sum.Denominator == value.Denominator
                ? new Rational(sum.Numerator + value.Numerator, sum.Denominator)
                : sum + value;
        return sum.CanonicalForm;
    }

    private static ERational ReducePeter(ReadOnlySpan<ERational> values)
    {
        var sum = ERational.Zero;
        foreach (var value in values)
            sum = sum.Denominator.Equals(value.Denominator)
                ? ERational.Create(sum.Numerator.Add(value.Numerator), sum.Denominator)
                : sum.Add(value);
        return sum.ToLowestTerms();
    }

    private unsafe (BigInteger N, BigInteger D) GmpExport(nint context)
    {
        // The product of all source denominators bounds the denominator. The original and common-grid datasets fit in 32 bytes.
        // The larger changing-denominator fixture has a separate conservative bound.
        int capacity = Scenario == "changing-64" ? 1024 : 32;
        byte* n = stackalloc byte[capacity];
        byte* d = stackalloc byte[capacity];
        if (CompetitiveNative.SumExport(context, n, d, (nuint)capacity, out nuint nBytes, out nuint dBytes, out int sign) == 0)
            throw new InvalidOperationException("The canonical GMP result exceeds its bounded output buffer.");
        return (sign * new BigInteger(new ReadOnlySpan<byte>(n, (int)nBytes), isUnsigned: true),
            new BigInteger(new ReadOnlySpan<byte>(d, (int)dBytes), isUnsigned: true));
    }

    private (BigInteger N, BigInteger D) GmpWithSetup()
    {
        nint context = CompetitiveNative.Prepare(source, null, source.Length, Sum, 0);
        try { return GmpExport(context); }
        finally { CompetitiveNative.Release(context); }
    }

    private static (BigInteger N, BigInteger D) Pair(ExactRatio value) => (value.N, value.D);

    [Benchmark] public double DoublePrepared() => CompetitiveMath.Run(Sum, binary, []);
    [Benchmark] public double NeumaierPrepared() => CompetitiveMath.Neumaier(Sum, binary, []);
    [Benchmark] public decimal DecimalPrepared() => CompetitiveMath.Run(Sum, dec, []);
    [Benchmark] public DRNumber64 Dr64Prepared() => DRNumber64.Sum(narrow);
    [Benchmark] public DRNumber128 Dr128Prepared() => DRNumber128.Sum(wide);
    [Benchmark] public (BigInteger N, BigInteger D) ManagedPrepared() => Pair(CompetitiveMath.Exact(Sum, managed, []));
    [Benchmark] public Rational RationalsPrepared() => ReduceRationals(rationals);
    [Benchmark] public ERational PeterPrepared() => ReducePeter(peter);
    [Benchmark] public (BigInteger N, BigInteger D) GmpPrepared() => GmpExport(gmp);
    [Benchmark] public NativeWord QuadPrepared() => CompetitiveNative.Run(quad);
    [Benchmark] public double DoubleFull() => CompetitiveMath.Run(Sum, CompetitiveMath.Load<double>(source), []);
    [Benchmark] public double NeumaierFull() => CompetitiveMath.Neumaier(Sum, CompetitiveMath.Load<double>(source), []);
    [Benchmark] public decimal DecimalFull() => CompetitiveMath.Run(Sum, CompetitiveMath.Load<decimal>(source), []);
    [Benchmark] public DRNumber64 Dr64Full() => DRNumber64.Sum(CompetitiveMath.Load<DRNumber64>(source));
    [Benchmark] public DRNumber128 Dr128Full() => DRNumber128.Sum(CompetitiveMath.Load<DRNumber128>(source));
    [Benchmark]
    public (BigInteger N, BigInteger D) ManagedFull() =>
        Pair(CompetitiveMath.Exact(Sum, Array.ConvertAll(source, x => x.Ratio), []));
    [Benchmark] public Rational RationalsFull() => ReduceRationals(Array.ConvertAll(source, LoadRational));
    [Benchmark] public ERational PeterFull() => ReducePeter(Array.ConvertAll(source, LoadPeter));
    [Benchmark] public (BigInteger N, BigInteger D) GmpFull() => GmpWithSetup();
    [Benchmark] public NativeWord QuadFull() => CompetitiveNative.Full(source, null, source.Length, Sum, 1);

    private static ExactRatio Decode((BigInteger N, BigInteger D) x) => new(x.N, x.D);
    private static ExactRatio Decode(Rational x)
    {
        var canonical = x.CanonicalForm;
        return new(canonical.Numerator, canonical.Denominator);
    }

    private static ExactRatio Decode(ERational x)
    {
        var canonical = x.ToLowestTerms();
        return new(new BigInteger(canonical.Numerator.ToBytes(true)), new BigInteger(canonical.Denominator.ToBytes(true)));
    }

    private static ExactRatio Decode(double x) =>
        CompetitiveMath.Binary(BitConverter.DoubleToUInt64Bits(x), 11, 52)!.Value;

    private static ExactRatio Decode(NativeWord x) =>
        CompetitiveMath.Binary(((UInt128)x.High << 64) | x.Low, 15, 112)!.Value;

    private ExactRatio[] QuadOperands() => Array.ConvertAll(source,
        x => Decode(CompetitiveNative.Full([x], null, 1, Sum, 1)));

    internal void Audit()
    {
        var expected = Decode(ManagedPrepared());
        var methods = new (string Method, ExactRatio Result, ExactRatio Full, ExactRatio[] Stored, int? Payload)[]
        {
            ("double", Decode(DoublePrepared()), Decode(DoubleFull()), Array.ConvertAll(binary, Decode), 8 * source.Length),
            ("neumaier", Decode(NeumaierPrepared()), Decode(NeumaierFull()), Array.ConvertAll(binary, Decode), 8 * source.Length),
            ("decimal", CompetitiveMath.DecimalValue(DecimalPrepared()), CompetitiveMath.DecimalValue(DecimalFull()),
                Array.ConvertAll(dec, CompetitiveMath.DecimalValue), 16 * source.Length),
            ("DR64", Decode(Dr64Prepared().AsFraction()), Decode(Dr64Full().AsFraction()),
                Array.ConvertAll(narrow, x => Decode(x.AsFraction())), 8 * source.Length),
            ("DR128", Decode(Dr128Prepared().AsFraction()), Decode(Dr128Full().AsFraction()),
                Array.ConvertAll(wide, x => Decode(x.AsFraction())), 16 * source.Length),
            ("BigInteger-rational", expected, Decode(ManagedFull()), managed, null),
            ("Rationals", Decode(RationalsPrepared()), Decode(RationalsFull()), Array.ConvertAll(rationals, Decode), null),
            ("ERational", Decode(PeterPrepared()), Decode(PeterFull()), Array.ConvertAll(peter, Decode), null),
            ("GMP", Decode(GmpPrepared()), Decode(GmpFull()), managed, null),
            ("binary128", Decode(QuadPrepared()), Decode(QuadFull()), QuadOperands(), 16 * source.Length)
        };
        foreach (var (method, result, full, stored, payload) in methods)
        {
            if (result != full || (method is "Rationals" or "ERational" or "GMP") && result != expected)
                throw new InvalidOperationException($"{Scenario}: {method} failed the exact output audit.");
            int preserved = stored.Where((x, i) => x == managed[i]).Count();
            var storedSum = CompetitiveMath.Exact(Sum, stored, []);
            var absolute = Absolute(result - expected);
            var denominator = BigInteger.Abs(expected.N);
            var relative = denominator.IsZero ? "" : Format(absolute / Absolute(expected));
            var normalized = denominator > expected.D ? absolute / Absolute(expected) : absolute;
            bool tolerance = normalized.N * BigInteger.Pow(10, 12) <= normalized.D;
            string rounding = method switch
            {
                "DR64" => (Dr64Prepared().Bits == DRNumber64.FromFraction(expected.N, expected.D).Bits).ToString(),
                "DR128" => (Dr128Prepared().Bits == DRNumber128.FromFraction(expected.N, expected.D).Bits).ToString(),
                _ => ""
            };
            Console.WriteLine($"{Scenario},{method},{source.Length},{preserved},{source.Length - preserved},0,{Format(expected)}," +
                $"{Format(result)},{result == expected},{tolerance},{rounding},{Format(absolute)},{relative},{Format(normalized)}," +
                $"{Format(Absolute(storedSum - expected))},{Format(Absolute(result - storedSum))},{payload},finite");
        }
    }

    private static ExactRatio Absolute(ExactRatio value) => new(BigInteger.Abs(value.N), value.D);
    private static string Format(ExactRatio value) => $"{value.N}/{value.D}";

    internal void NativeMemory()
    {
        var methods = new (string Method, Action Prepared, Action Full, nint State)[]
        {
            ("GMP", () => GmpPrepared(), () => GmpFull(), gmp),
            ("binary128", () => QuadPrepared(), () => QuadFull(), quad)
        };
        foreach (var (method, prepared, full, state) in methods)
        {
            prepared();
            CompetitiveNative.MeasureStart();
            prepared();
            CompetitiveNative.MeasureStop(out var warm);
            CompetitiveNative.MeasureStart();
            full();
            CompetitiveNative.MeasureStop(out var fresh);
            Console.WriteLine($"{Scenario},{method},{CompetitiveNative.SumRetained(state)},{warm.Gross},{warm.Peak},{fresh.Gross},{fresh.Peak}");
        }
    }
}
