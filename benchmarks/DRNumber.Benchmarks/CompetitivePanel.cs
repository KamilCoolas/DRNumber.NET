using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using DRNumber;

public enum CompetitiveOperation { Add, Multiply, Divide, Invoice, Sum, Dot, Covariance, Variance }

[StructLayout(LayoutKind.Sequential)]
public readonly record struct CompetitiveOperand(long N, long D = 1, long Shift = 0)
{
    internal ExactRatio Ratio => Shift >= 0
        ? ExactRatio.Create((BigInteger)N << (int)Shift, D)
        : ExactRatio.Create(N, (BigInteger)D << (int)-Shift);
}

internal static class CompetitiveCases
{
    internal static readonly string[] Names = [
        "rational-add", "unit-conversion", "ratio", "decimal-invoice",
        "mixed-ratio", "shared-sum", "changing-sum", "dot", "covariance",
        "variance", "wide-exponent", "cancellation"
    ];

    internal static (CompetitiveOperation Op, CompetitiveOperand[] X, CompetitiveOperand[] Y) Get(string name) =>
        name switch
        {
            "rational-add" => (CompetitiveOperation.Add, [new(1, 7)], [new(1, 11)]),
            "unit-conversion" => (CompetitiveOperation.Multiply, [new(127, 5)], [new(5, 127)]),
            "ratio" => (CompetitiveOperation.Divide, [new(13, 17)], [new(7, 23)]),
            "decimal-invoice" => (CompetitiveOperation.Invoice, [new(5985, 100)], [new(1, 7)]),
            "mixed-ratio" => (CompetitiveOperation.Divide, [new(5, 1, -3)], [new(1, 7)]),
            "shared-sum" => Make(CompetitiveOperation.Sum, 64, _ => 1009, false),
            "changing-sum" => Make(CompetitiveOperation.Sum, 16, i => 1009 + i * 6L, false),
            "dot" => Make(CompetitiveOperation.Dot, 64, _ => 1009, false),
            "covariance" => Make(CompetitiveOperation.Covariance, 32, _ => 1009, true),
            "variance" => Make(CompetitiveOperation.Variance, 32, _ => 1009, true),
            "wide-exponent" => (CompetitiveOperation.Add, [new(1, 1, 1100)], [new(1, 3)]),
            "cancellation" => (CompetitiveOperation.Sum, [new(1, 1, 70), new(1), new(-1, 1, 70), new(7)],
                [new(0), new(0), new(0), new(0)]),
            _ => throw new ArgumentOutOfRangeException(nameof(name))
        };

    private static (CompetitiveOperation, CompetitiveOperand[], CompetitiveOperand[]) Make(
        CompetitiveOperation op, int count, Func<int, long> denominator, bool offset)
    {
        var x = new CompetitiveOperand[count];
        var y = new CompetitiveOperand[count];
        for (int i = 0; i < count; i++)
        {
            long d = denominator(i);
            long n = (i % 5 == 0 ? -1 : 1) * (2L * i + 1);
            x[i] = new(offset ? n + 4_000_000_000 * d : n, d);
            y[i] = op is CompetitiveOperation.Sum or CompetitiveOperation.Variance ? new(0) :
                new(offset ? 5_000_000_000 * d + 2 * n - (i % 3) : 2 * n - (i % 3), d);
        }

        return (op, x, y);
    }
}

internal readonly record struct ExactRatio(BigInteger N, BigInteger D)
{
    internal static ExactRatio Zero => new(0, 1);
    internal static ExactRatio Create(BigInteger n, BigInteger d)
    {
        if (d.Sign < 0) { n = -n; d = -d; }
        var factor = BigInteger.GreatestCommonDivisor(n, d);
        return new(n / factor, d / factor);
    }

    public static ExactRatio operator +(ExactRatio x, ExactRatio y)
    {
        if (x.D == y.D) return Create(x.N + y.N, x.D);
        BigInteger shared = BigInteger.GreatestCommonDivisor(x.D, y.D);
        BigInteger left = x.D / shared, right = y.D / shared;
        return Create(x.N * right + y.N * left, left * y.D);
    }

    public static ExactRatio operator -(ExactRatio x, ExactRatio y) => x + new ExactRatio(-y.N, y.D);

    public static ExactRatio operator *(ExactRatio x, ExactRatio y)
    {
        BigInteger a = BigInteger.GreatestCommonDivisor(x.N, y.D);
        BigInteger b = BigInteger.GreatestCommonDivisor(y.N, x.D);
        return new((x.N / a) * (y.N / b), (x.D / b) * (y.D / a));
    }

    public static ExactRatio operator /(ExactRatio x, ExactRatio y) => x * Create(y.D, y.N);

    internal (double Value, double Log2) MeasureError(ExactRatio other)
    {
        var delta = this - other;
        if (delta.N.IsZero) return (0, double.NegativeInfinity);
        BigInteger den = BigInteger.Abs(N) <= D ? delta.D : delta.D * BigInteger.Abs(N);
        BigInteger num = BigInteger.Abs(N) <= D ? BigInteger.Abs(delta.N) : BigInteger.Abs(delta.N) * D;
        int nshift = Math.Max(0, checked((int)num.GetBitLength()) - 53);
        int dshift = Math.Max(0, checked((int)den.GetBitLength()) - 53);
        double mantissa = (double)(num >> nshift) / (double)(den >> dshift);
        return (Math.ScaleB(mantissa, nshift - dshift), Math.Log2(mantissa) + nshift - dshift);
    }
}

internal static class CompetitiveMath
{
    internal static T[] Load<T>(CompetitiveOperand[] source) where T : struct, INumber<T> =>
        Array.ConvertAll(source, Convert<T>);

    private static T Convert<T>(CompetitiveOperand input) where T : struct, INumber<T>
    {
        if (typeof(T) == typeof(DRNumber64))
            return (T)(object)(input.Shift == 0 ? DRNumber64.FromFraction(input.N, input.D) :
                DRNumber64.FromFraction(input.Ratio.N, input.Ratio.D));
        if (typeof(T) == typeof(DRNumber128))
            return (T)(object)(input.Shift == 0 ? DRNumber128.FromFraction(input.N, input.D) :
                DRNumber128.FromFraction(input.Ratio.N, input.Ratio.D));
        if (typeof(T) == typeof(double))
            return (T)(object)Math.ScaleB((double)input.N / input.D, (int)input.Shift);
        if (input.Shift > 95 || input.Shift < -95) throw new OverflowException();
        T ratio = T.CreateChecked(input.N) / T.CreateChecked(input.D);
        if (input.Shift == 0) return ratio;
        T scale = T.CreateChecked(BigInteger.One << (int)Math.Abs(input.Shift));
        return input.Shift > 0 ? ratio * scale : ratio / scale;
    }

    internal static T Run<T>(CompetitiveOperation op, T[] x, T[] y) where T : struct, INumber<T>
    {
        switch (op)
        {
            case CompetitiveOperation.Add: return x[0] + y[0];
            case CompetitiveOperation.Multiply: return x[0] * y[0];
            case CompetitiveOperation.Divide: return x[0] / y[0];
            case CompetitiveOperation.Invoice: return x[0] - x[0] * y[0];
        }
        if (typeof(T) == typeof(DRNumber64))
        {
            var a = (DRNumber64[])(object)x;
            var b = (DRNumber64[])(object)y;
            return (T)(object)(op switch
            {
                CompetitiveOperation.Sum => DRNumber64.Sum(a),
                CompetitiveOperation.Dot => DRNumber64.DotProduct(a, b),
                CompetitiveOperation.Covariance => Statistics64.PopulationCovariance(a, b),
                _ => Statistics64.PopulationVariance(a)
            });
        }
        if (typeof(T) == typeof(DRNumber128))
        {
            var a = (DRNumber128[])(object)x;
            var b = (DRNumber128[])(object)y;
            return (T)(object)(op switch
            {
                CompetitiveOperation.Sum => DRNumber128.Sum(a),
                CompetitiveOperation.Dot => DRNumber128.DotProduct(a, b),
                CompetitiveOperation.Covariance => Statistics128.PopulationCovariance(a, b),
                _ => Statistics128.PopulationVariance(a)
            });
        }
        T result = T.Zero, mx = T.Zero, my = T.Zero;
        if (op >= CompetitiveOperation.Covariance)
        {
            foreach (T value in x) mx += value;
            foreach (T value in y) my += value;
            mx /= T.CreateChecked(x.Length);
            my /= T.CreateChecked(x.Length);
        }
        for (int i = 0; i < x.Length; i++)
        {
            T dx = x[i] - mx;
            result += op switch
            {
                CompetitiveOperation.Sum => x[i],
                CompetitiveOperation.Dot => x[i] * y[i],
                CompetitiveOperation.Covariance => dx * (y[i] - my),
                _ => dx * dx
            };
        }
        return op >= CompetitiveOperation.Covariance ? result / T.CreateChecked(x.Length) : result;
    }

    internal static double Neumaier(CompetitiveOperation op, double[] x, double[] y)
    {
        if (op is not (CompetitiveOperation.Sum or CompetitiveOperation.Dot)) return Run(op, x, y);
        double total = 0, correction = 0;
        for (int i = 0; i < x.Length; i++)
        {
            double value = op == CompetitiveOperation.Sum ? x[i] : x[i] * y[i];
            double next = total + value;
            correction += Math.Abs(total) >= Math.Abs(value) ? (total - next) + value : (value - next) + total;
            total = next;
        }
        return total + correction;
    }

    internal static ExactRatio Exact(CompetitiveOperation op, ExactRatio[] x, ExactRatio[] y)
    {
        switch (op)
        {
            case CompetitiveOperation.Add: return x[0] + y[0];
            case CompetitiveOperation.Multiply: return x[0] * y[0];
            case CompetitiveOperation.Divide: return x[0] / y[0];
            case CompetitiveOperation.Invoice: return x[0] - x[0] * y[0];
        }
        var result = ExactRatio.Zero;
        if (op == CompetitiveOperation.Sum)
        {
            foreach (var value in x) result += value;
        }
        else if (op == CompetitiveOperation.Dot)
        {
            for (int i = 0; i < x.Length; i++) result += x[i] * y[i];
        }
        else
        {
            var count = new ExactRatio(x.Length, 1);
            var mx = Exact(CompetitiveOperation.Sum, x, y) / count;
            var my = op == CompetitiveOperation.Covariance ? Exact(CompetitiveOperation.Sum, y, x) / count : ExactRatio.Zero;
            for (int i = 0; i < x.Length; i++)
            {
                var dx = x[i] - mx;
                result += dx * (op == CompetitiveOperation.Variance ? dx : y[i] - my);
            }
            result /= count;
        }
        return result;
    }

    internal static ExactRatio? Binary(UInt128 word, int exponentBits, int fractionBits)
    {
        int bias = (1 << (exponentBits - 1)) - 1;
        UInt128 hidden = UInt128.One << fractionBits;
        int exponent = (int)((word >> fractionBits) & ((1U << exponentBits) - 1));
        if (exponent == 2 * bias + 1) return null;
        BigInteger n = (BigInteger)((word & (hidden - 1)) + (exponent == 0 ? 0 : hidden));
        if ((word >> (exponentBits + fractionBits)) != 0) n = -n;
        int scale = Math.Max(1, exponent) - bias - fractionBits;
        return ExactRatio.Create(n << Math.Max(0, scale), BigInteger.One << Math.Max(0, -scale));
    }

    internal static ExactRatio DecimalValue(decimal value)
    {
        Span<int> parts = stackalloc int[4];
        decimal.GetBits(value, parts);
        BigInteger n = (uint)parts[0] | ((BigInteger)(uint)parts[1] << 32) | ((BigInteger)(uint)parts[2] << 64);
        return ExactRatio.Create(parts[3] < 0 ? -n : n, BigInteger.Pow(10, (parts[3] >> 16) & 255));
    }
}

[StructLayout(LayoutKind.Sequential)]
public readonly record struct NativeWord(ulong Low, ulong High);
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct NativeMemory(ulong Gross, ulong Live, ulong Peak);

internal static class CompetitiveNative
{
    private const string Library = "drn_competitive";

    [DllImport(Library, EntryPoint = "drn_sum_export")]
    internal static extern unsafe int SumExport(nint context, byte* n, byte* d, nuint capacity,
        out nuint nLength, out nuint dLength, out int sign);
    [DllImport(Library, EntryPoint = "drn_sum_retained")]
    internal static extern int SumRetained(nint context);

    [DllImport(Library, EntryPoint = "drn_native_init")]
    internal static extern void Initialize();
    [DllImport(Library, EntryPoint = "drn_prepare")]
    internal static extern nint Prepare(CompetitiveOperand[] x, CompetitiveOperand[]? y, int count, CompetitiveOperation op, int quad);
    [DllImport(Library, EntryPoint = "drn_run")]
    internal static extern NativeWord Run(nint context);
    [DllImport(Library, EntryPoint = "drn_full")]
    internal static extern NativeWord Full(CompetitiveOperand[] x, CompetitiveOperand[]? y, int count, CompetitiveOperation op, int quad);
    [DllImport(Library, EntryPoint = "drn_release")]
    internal static extern void Release(nint context);
    [DllImport(Library, EntryPoint = "drn_exact_text")]
    internal static extern int ExactText(nint context, byte[] bytes, int capacity);
    [DllImport(Library, EntryPoint = "drn_measure_start")]
    internal static extern void MeasureStart();
    [DllImport(Library, EntryPoint = "drn_measure_stop")]
    internal static extern void MeasureStop(out NativeMemory memory);
    [DllImport(Library, EntryPoint = "drn_retained_bytes")]
    internal static extern int RetainedBytes(nint context);
}

[MemoryDiagnoser]
public class WidthCompetitivePanel
{
    private CompetitiveOperation op;
    private CompetitiveOperand[] x = [], y = [];
    private (double[] X, double[] Y) f64;
    private (decimal[] X, decimal[] Y) dec;
    private (DRNumber64[] X, DRNumber64[] Y) dr64;
    private (DRNumber128[] X, DRNumber128[] Y) dr128;
    private (ExactRatio[] X, ExactRatio[] Y) exact;
    private bool decimalSupported;
    private nint gmp, quad;

    public IEnumerable<string> Tasks => CompetitiveCases.Names;

    [ParamsSource(nameof(Tasks))]
    public string Scenario { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        (op, x, y) = CompetitiveCases.Get(Scenario);
        f64 = Load<double>();
        decimalSupported = Scenario != "wide-exponent";
        if (decimalSupported) dec = Load<decimal>();
        if (decimalSupported) dr64 = Load<DRNumber64>();
        dr128 = Load<DRNumber128>();
        exact = (Array.ConvertAll(x, input => input.Ratio), Array.ConvertAll(y, input => input.Ratio));
        CompetitiveNative.Initialize();
        gmp = CompetitiveNative.Prepare(x, y, x.Length, op, 0);
        quad = CompetitiveNative.Prepare(x, y, x.Length, op, 1);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        CompetitiveNative.Release(gmp);
        CompetitiveNative.Release(quad);
    }

    private (T[] X, T[] Y) Load<T>() where T : struct, INumber<T> =>
        (CompetitiveMath.Load<T>(x), CompetitiveMath.Load<T>(y));

    private T Full<T>() where T : struct, INumber<T> =>
        CompetitiveMath.Run(op, CompetitiveMath.Load<T>(x), CompetitiveMath.Load<T>(y));

    [Benchmark] public double DoublePrepared() => CompetitiveMath.Run(op, f64.X, f64.Y);
    [Benchmark] public double DoubleFull() => Full<double>();
    [Benchmark] public double NeumaierPrepared() => CompetitiveMath.Neumaier(op, f64.X, f64.Y);
    [Benchmark] public double NeumaierFull() => CompetitiveMath.Neumaier(op, CompetitiveMath.Load<double>(x), CompetitiveMath.Load<double>(y));
    [Benchmark] public decimal DecimalPrepared() => decimalSupported ? CompetitiveMath.Run(op, dec.X, dec.Y) : 0;
    [Benchmark] public decimal DecimalFull() => decimalSupported ? Full<decimal>() : 0;
    [Benchmark] public DRNumber64 Dr64Prepared() => decimalSupported ? CompetitiveMath.Run(op, dr64.X, dr64.Y) : default;
    [Benchmark] public DRNumber64 Dr64Full() => decimalSupported ? Full<DRNumber64>() : default;
    [Benchmark] public DRNumber128 Dr128Prepared() => CompetitiveMath.Run(op, dr128.X, dr128.Y);
    [Benchmark] public DRNumber128 Dr128Full() => Full<DRNumber128>();
    [Benchmark] public (BigInteger N, BigInteger D) RationalPrepared() => Pair(CompetitiveMath.Exact(op, exact.X, exact.Y));
    [Benchmark]
    public (BigInteger N, BigInteger D) RationalFull() => Pair(CompetitiveMath.Exact(op,
        Array.ConvertAll(x, input => input.Ratio), Array.ConvertAll(y, input => input.Ratio)));
    [Benchmark] public NativeWord GmpPrepared() => CompetitiveNative.Run(gmp);
    [Benchmark] public NativeWord GmpFull() => CompetitiveNative.Full(x, y, x.Length, op, 0);
    [Benchmark] public NativeWord QuadPrepared() => CompetitiveNative.Run(quad);
    [Benchmark] public NativeWord QuadFull() => CompetitiveNative.Full(x, y, x.Length, op, 1);

    private static (BigInteger, BigInteger) Pair(ExactRatio value) => (value.N, value.D);

    private static ExactRatio DecodePair((BigInteger N, BigInteger D) f) => ExactRatio.Create(f.N, f.D);

    private static ExactRatio? DecodeDouble(double value) => CompetitiveMath.Binary(BitConverter.DoubleToUInt64Bits(value), 11, 52);

    private static ExactRatio? DecodeQuad(NativeWord word) => CompetitiveMath.Binary(((UInt128)word.High << 64) | word.Low, 15, 112);

    private static ExactRatio DecodeGmp(nint context)
    {
        var text = new byte[8192];
        if (CompetitiveNative.ExactText(context, text, text.Length) == 0) throw new InvalidOperationException("GMP result exceeds audit buffer.");
        string[] fields = System.Text.Encoding.ASCII.GetString(text, 0, Array.IndexOf(text, (byte)0)).Split('/');
        return ExactRatio.Create(BigInteger.Parse(fields[0], CultureInfo.InvariantCulture),
            fields.Length == 1 ? BigInteger.One : BigInteger.Parse(fields[1], CultureInfo.InvariantCulture));
    }

    internal void Audit()
    {
        var expected = DecodePair(RationalPrepared());
        _ = GmpPrepared();
        if (DecodeGmp(gmp) != expected || DecodePair(RationalFull()) != expected)
            throw new InvalidOperationException($"Independent managed/GMP exact mismatch for {Scenario}.");

        var results = new (string Method, ExactRatio? Value, int Preserved, int? Payload)[]
        {
            ("double", DecodeDouble(DoublePrepared()), Count(f64, DecodeDouble), x.Length * 16),
            ("neumaier", DecodeDouble(NeumaierPrepared()), Count(f64, DecodeDouble), x.Length * 16),
            ("decimal", decimalSupported ? CompetitiveMath.DecimalValue(DecimalPrepared()) : null,
                decimalSupported ? Count(dec, a => CompetitiveMath.DecimalValue(a)) : 0, decimalSupported ? x.Length * 32 : null),
            ("DR64", decimalSupported ? DecodePair(Dr64Prepared().AsFraction()) : null,
                decimalSupported ? Count(dr64, a => DecodePair(a.AsFraction())) : 0, decimalSupported ? x.Length * 16 : null),
            ("DR128", DecodePair(Dr128Prepared().AsFraction()), Count(dr128, a => DecodePair(a.AsFraction())), x.Length * 32),
            ("BigInteger-rational", expected, x.Length * 2, null),
            ("GMP", DecodeGmp(gmp), x.Length * 2, CompetitiveNative.RetainedBytes(gmp)),
            ("binary128", DecodeQuad(QuadPrepared()), CountQuad(), CompetitiveNative.RetainedBytes(quad))
        };
        foreach (var (method, value, preserved, payload) in results)
        {
            var (error, log2) = value.HasValue ? expected.MeasureError(value.Value) :
                (double.PositiveInfinity, double.PositiveInfinity);
            string correctlyRounded = method switch
            {
                "DR64" when decimalSupported => (Dr64Prepared().Bits == DRNumber64.FromFraction(expected.N, expected.D).Bits).ToString(),
                "DR128" => (Dr128Prepared().Bits == DRNumber128.FromFraction(expected.N, expected.D).Bits).ToString(),
                _ => ""
            };
            Console.WriteLine($"{Scenario},{method},{x.Length * 2},{preserved},{value == expected},{correctlyRounded},{error <= 1e-12}," +
                $"{error:R},{log2:R},{payload?.ToString() ?? ""},{(value.HasValue ? "finite" : "unsupported")}");
        }
    }

    internal void AuditNativeMemory()
    {
        foreach (var (method, context, quadMode) in new[] { ("GMP", gmp, 0), ("binary128", quad, 1) })
        {
            _ = CompetitiveNative.Run(context);
            CompetitiveNative.MeasureStart();
            _ = CompetitiveNative.Run(context);
            CompetitiveNative.MeasureStop(out var warm);
            CompetitiveNative.MeasureStart();
            _ = CompetitiveNative.Full(x, y, x.Length, op, quadMode);
            CompetitiveNative.MeasureStop(out var fresh);
            Console.WriteLine($"{Scenario},{method},{warm.Gross},{warm.Peak},{fresh.Gross},{fresh.Peak}");
        }
    }

    private int Count<T>((T[] X, T[] Y) values, Func<T, ExactRatio?> decode)
    {
        int count = 0;
        for (int i = 0; i < x.Length; i++)
        {
            if (decode(values.X[i]) == exact.X[i]) count++;
            if (decode(values.Y[i]) == exact.Y[i]) count++;
        }
        return count;
    }

    private int CountQuad()
    {
        int count = 0;
        for (int i = 0; i < x.Length; i++)
        {
            if (DecodeQuad(CompetitiveNative.Full([x[i]], [new(0)], 1, CompetitiveOperation.Add, 1)) == exact.X[i]) count++;
            if (DecodeQuad(CompetitiveNative.Full([y[i]], [new(0)], 1, CompetitiveOperation.Add, 1)) == exact.Y[i]) count++;
        }
        return count;
    }
}
