using System.Numerics;
using BenchmarkDotNet.Attributes;
using DRNumber;

public readonly record struct MeasuredStatistics<T>(T MeanX, T MeanY, T PopulationVarianceX,
    T PopulationVarianceY, T PopulationCovariance, T SampleVarianceX, T SampleVarianceY,
    T SampleCovariance, T Slope, T ValueAtFirstX);

public interface IBatchOps<T> where T : struct
{
    static abstract T Make(BigInteger n, BigInteger d);
    static abstract void Add(ExactAccumulator accumulator, T x);
    static abstract void Product(ExactAccumulator accumulator, T x, T y);
    static abstract T Final(ExactAccumulator accumulator);
    static abstract T Sum(T[] values);
    static abstract T Dot(T[] x, T[] y);
    static abstract T ReusedDot(ExactAccumulator accumulator, T[] x, T[] y);
    static abstract T Mean(T[] x);
    static abstract MeasuredStatistics<T> Separate(T[] x, T[] y);
    static abstract MeasuredStatistics<T> Stats(T[] x, T[] y);
    static abstract object Snapshot(object moments);
    static abstract object PrepareMoments(T[] x, T[] y);
    static abstract MeasuredStatistics<T> Query(object moments);
    static abstract MeasuredStatistics<T> ReuseMoments(object moments, T[] x, T[] y);
    static abstract MeasuredStatistics<T> AppendMoments(object moments, T[] x, T[] y);
    static abstract MeasuredStatistics<T> MergeMoments(object left, object right);
    static abstract T Parse(string text);
    static abstract string Write(T value);
}

public static class BatchData
{
    public static (BigInteger N, BigInteger D) At(string shape, int i, bool second = false)
    {
        int sign = (i + (second ? i % 3 : 0)) % 5 == 0 ? -1 : 1;
        int n = (2 * (i % 2048) + (second ? 5 : 1)) * sign;
        return shape switch
        {
            "Integer" => (n, 1),
            "Dyadic" => (n, 1 << (i % 6)),
            "Few" => (n, i % 3 == 0 ? 1013 : 1009),
            "Growth" => (n, 1000003 + 30 * i),
            "Wide" => ((BigInteger)n << (16 * (i % 28)), 1009),
            "Mixed" => (n, i % 3 == 0 ? 16 : 1009),
            "Cancel" => (i % 2 == 0 ? 1_000_001 : -1_000_001, 1009),
            "Capacity" => (((BigInteger.One << 110) + 2 * i + 1) * sign, 1009),
            _ => (n, 1009)
        };
    }

    public static (T[] X, T[] Y) Prepare<T, TOps>(string shape, int count) where T : struct
        where TOps : struct, IBatchOps<T>
    {
        var x = new T[count];
        var y = new T[count];
        for (int i = 0; i < count; i++)
        {
            var a = At(shape, i);
            var b = At(shape, i, true);
            x[i] = TOps.Make(a.N, a.D);
            y[i] = TOps.Make(b.N, b.D);
        }

        return (x, y);
    }
}

[MemoryDiagnoser]
[GenericTypeArguments(typeof(DRNumber64), typeof(Batch64))]
[GenericTypeArguments(typeof(DRNumber128), typeof(Batch128))]
public class WidthBatchReductions<T, TOps> where T : struct where TOps : struct, IBatchOps<T>
{
    private T[] x = [], y = [];
    private readonly ExactAccumulator state = new();

    [ParamsSource(nameof(Cases))]
    public string Scenario { get; set; } = "";

    public IEnumerable<string> Cases => Environment.GetEnvironmentVariable("DRN_BATCH_MATRIX") switch
    {
        "dyadic" => ["Dyadic:64"],
        "scaling" => ["Common:16", "Common:64", "Common:256", "Common:1024", "Common:10000", "Common:100000"],
        "shapes" => ["Integer:1024", "Dyadic:64", "Few:1024", "Growth:16", "Wide:64", "Mixed:256", "Cancel:1024", "Capacity:64"],
        _ => ["Common:1024"]
    };

    [GlobalSetup]
    public void Setup()
    {
        var parts = Scenario.Split(':');
        (x, y) = BatchData.Prepare<T, TOps>(parts[0], int.Parse(parts[1]));
        var reference = new ExactAccumulator();
        foreach (T value in x) TOps.Add(reference, value);
        if (!TOps.Final(reference).Equals(Sum()))
            throw new InvalidOperationException("Sum benchmark changed the numerical contract.");
        reference.Clear();
        for (int i = 0; i < x.Length; i++) TOps.Product(reference, x[i], y[i]);
        if (!TOps.Final(reference).Equals(Dot()) || !Dot().Equals(ReusedDot()))
            throw new InvalidOperationException("Dot benchmark changed the numerical contract.");
    }

    [Benchmark] public T Sum() => TOps.Sum(x);
    [Benchmark] public T Dot() => TOps.Dot(x, y);
    [Benchmark] public T ReusedDot() => TOps.ReusedDot(state, x, y);
}

[MemoryDiagnoser]
[GenericTypeArguments(typeof(DRNumber64), typeof(Batch64))]
[GenericTypeArguments(typeof(DRNumber128), typeof(Batch128))]
public class WidthBatchMoments<T, TOps> where T : struct where TOps : struct, IBatchOps<T>
{
    private T[] x = [], y = [];
    private object snapshot = null!, state = null!, left = null!, right = null!;

    [ParamsSource(nameof(Cases))]
    public string Scenario { get; set; } = "";

    public IEnumerable<string> Cases => Environment.GetEnvironmentVariable("DRN_BATCH_MATRIX") == "shapes"
        ? ["Common:256", "Mixed:256", "Wide:64"] : ["Common:1024"];

    [GlobalSetup]
    public void Setup()
    {
        var parts = Scenario.Split(':');
        (x, y) = BatchData.Prepare<T, TOps>(parts[0], int.Parse(parts[1]));
        int mid = x.Length / 2;
        snapshot = TOps.Snapshot(TOps.PrepareMoments(x, y));
        state = TOps.PrepareMoments(x, y);
        left = TOps.PrepareMoments(x[..mid], y[..mid]);
        right = TOps.PrepareMoments(x[mid..], y[mid..]);
        if (!Separate().Equals(Fresh()) || !Fresh().Equals(Query()) ||
            !Fresh().Equals(Reused()) || !Fresh().Equals(Append()) || !Fresh().Equals(Merge()))
            throw new InvalidOperationException("Statistics benchmark changed the numerical contract.");
    }

    [Benchmark] public T SingleMean() => TOps.Mean(x);
    [Benchmark] public MeasuredStatistics<T> Separate() => TOps.Separate(x, y);
    [Benchmark] public MeasuredStatistics<T> Fresh() => TOps.Stats(x, y);
    [Benchmark] public MeasuredStatistics<T> Query() => TOps.Query(snapshot);
    [Benchmark] public MeasuredStatistics<T> Reused() => TOps.ReuseMoments(state, x, y);
    [Benchmark] public MeasuredStatistics<T> Append() => TOps.AppendMoments(state, x, y);
    [Benchmark] public MeasuredStatistics<T> Merge() => TOps.MergeMoments(left, right);
}

[MemoryDiagnoser]
[GenericTypeArguments(typeof(DRNumber64), typeof(Batch64))]
[GenericTypeArguments(typeof(DRNumber128), typeof(Batch128))]
public class WidthBatchComplete<T, TOps> where T : struct where TOps : struct, IBatchOps<T>
{
    private string[] textX = [], textY = [];
    private T[] x = [], y = [];
    private T dot;

    [Params(256)]
    public int Count { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        textX = new string[Count];
        textY = new string[Count];
        for (int i = 0; i < Count; i++)
        {
            var a = BatchData.At("Common", i);
            var b = BatchData.At("Common", i, true);
            textX[i] = FormattableString.Invariant($"{a.N}/{a.D}");
            textY[i] = FormattableString.Invariant($"{b.N}/{b.D}");
        }

        (x, y) = Ingress();
        dot = TOps.Dot(x, y);
    }

    [Benchmark]
    public (T[], T[]) Ingress()
    {
        var xs = new T[Count];
        var ys = new T[Count];
        for (int i = 0; i < Count; i++)
        {
            xs[i] = TOps.Parse(textX[i]);
            ys[i] = TOps.Parse(textY[i]);
        }
        return (xs, ys);
    }

    [Benchmark]
    public string DotTask()
    {
        var (xs, ys) = Ingress();
        return TOps.Write(TOps.Dot(xs, ys));
    }

    [Benchmark]
    public string StatisticsTask()
    {
        var (xs, ys) = Ingress();
        return System.Text.Json.JsonSerializer.Serialize(TOps.Stats(xs, ys));
    }

    [Benchmark]
    public string SerializeDot() => TOps.Write(dot);

    [Benchmark]
    public T PreparedDot() => TOps.Dot(x, y);

    [Benchmark]
    public MeasuredStatistics<T> PreparedStatistics() => TOps.Stats(x, y);
}

public readonly struct Batch64 : IBatchOps<DRNumber64>
{
    public static DRNumber64 Make(BigInteger n, BigInteger d) => DRNumber64.FromFraction(n, d);
    public static void Add(ExactAccumulator accumulator, DRNumber64 x) => accumulator.Add(x);
    public static void Product(ExactAccumulator accumulator, DRNumber64 x, DRNumber64 y) => accumulator.AddProduct(x, y);
    public static DRNumber64 Final(ExactAccumulator accumulator) => accumulator.ToDRNumber64();

    public static DRNumber64 Sum(DRNumber64[] values)
    {
        return DRNumber64.Sum(values);
    }

    public static DRNumber64 Dot(DRNumber64[] x, DRNumber64[] y)
    {
        return DRNumber64.DotProduct(x, y);
    }

    public static DRNumber64 ReusedDot(ExactAccumulator state, DRNumber64[] x, DRNumber64[] y)
    {
        state.Clear();
        state.AddProducts(x, y);
        return state.ToDRNumber64();
    }

    public static DRNumber64 Mean(DRNumber64[] x) => Statistics64.Mean(x);

    public static MeasuredStatistics<DRNumber64> Separate(DRNumber64[] x, DRNumber64[] y)
    {
        var fit = Statistics64.FitLine(x, y);
        return new(Statistics64.Mean(x), Statistics64.Mean(y), Statistics64.PopulationVariance(x),
            Statistics64.PopulationVariance(y), Statistics64.PopulationCovariance(x, y), Statistics64.SampleVariance(x),
            Statistics64.SampleVariance(y), Statistics64.SampleCovariance(x, y), fit.Slope, fit.ValueAtFirstX);
    }

    public static MeasuredStatistics<DRNumber64> Stats(DRNumber64[] x, DRNumber64[] y)
    {
        return Consume(Statistics64.Summarize(x, y));
    }

    public static object PrepareMoments(DRNumber64[] x, DRNumber64[] y)
    {
        var state = new ExactMoments();
        state.AddRange(x, y);
        return state;
    }

    public static object Snapshot(object moments)
    {
        return ((ExactMoments)moments).Snapshot();
    }

    public static MeasuredStatistics<DRNumber64> Query(object moments)
    {
        return Consume(((ExactMomentsSnapshot)moments).ToStatistics64());
    }

    public static MeasuredStatistics<DRNumber64> ReuseMoments(object moments, DRNumber64[] x, DRNumber64[] y)
    {
        var state = (ExactMoments)moments;
        state.Clear();
        state.AddRange(x, y);
        return Query(state.Snapshot());
    }

    public static MeasuredStatistics<DRNumber64> AppendMoments(object moments, DRNumber64[] x, DRNumber64[] y)
    {
        var state = (ExactMoments)moments;
        state.Clear();
        int half = x.Length / 2;
        state.AddRange(x.AsSpan(0, half), y.AsSpan(0, half));
        state.AddRange(x.AsSpan(half), y.AsSpan(half));
        return Query(state.Snapshot());
    }

    public static MeasuredStatistics<DRNumber64> MergeMoments(object left, object right)
    {
        var state = new ExactMoments();
        state.Merge((ExactMoments)left);
        state.Merge((ExactMoments)right);
        return Query(state.Snapshot());
    }

    public static DRNumber64 Parse(string text) => DRNumber64.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
    public static string Write(DRNumber64 value) => System.Text.Json.JsonSerializer.Serialize(value);

    private static MeasuredStatistics<DRNumber64> Consume(BatchStatistics<DRNumber64> result) => new(result.MeanX, result.MeanY,
        result.PopulationVarianceX, result.PopulationVarianceY, result.PopulationCovariance,
        result.SampleVarianceX!.Value, result.SampleVarianceY!.Value, result.SampleCovariance!.Value,
        result.FitLine!.Value.Slope, result.FitLine.Value.ValueAtFirstX);

}

public readonly struct Batch128 : IBatchOps<DRNumber128>
{
    public static DRNumber128 Make(BigInteger n, BigInteger d) => DRNumber128.FromFraction(n, d);
    public static void Add(ExactAccumulator accumulator, DRNumber128 x) => accumulator.Add(x);
    public static void Product(ExactAccumulator accumulator, DRNumber128 x, DRNumber128 y) => accumulator.AddProduct(x, y);
    public static DRNumber128 Final(ExactAccumulator accumulator) => accumulator.ToDRNumber128();

    public static DRNumber128 Sum(DRNumber128[] values)
    {
        return DRNumber128.Sum(values);
    }

    public static DRNumber128 Dot(DRNumber128[] x, DRNumber128[] y)
    {
        return DRNumber128.DotProduct(x, y);
    }

    public static DRNumber128 ReusedDot(ExactAccumulator state, DRNumber128[] x, DRNumber128[] y)
    {
        state.Clear();
        state.AddProducts(x, y);
        return state.ToDRNumber128();
    }

    public static DRNumber128 Mean(DRNumber128[] x) => Statistics128.Mean(x);

    public static MeasuredStatistics<DRNumber128> Separate(DRNumber128[] x, DRNumber128[] y)
    {
        var fit = Statistics128.FitLine(x, y);
        return new(Statistics128.Mean(x), Statistics128.Mean(y), Statistics128.PopulationVariance(x),
            Statistics128.PopulationVariance(y), Statistics128.PopulationCovariance(x, y), Statistics128.SampleVariance(x),
            Statistics128.SampleVariance(y), Statistics128.SampleCovariance(x, y), fit.Slope, fit.ValueAtFirstX);
    }

    public static MeasuredStatistics<DRNumber128> Stats(DRNumber128[] x, DRNumber128[] y)
    {
        return Consume(Statistics128.Summarize(x, y));
    }

    public static object PrepareMoments(DRNumber128[] x, DRNumber128[] y)
    {
        var state = new ExactMoments();
        state.AddRange(x, y);
        return state;
    }

    public static object Snapshot(object moments)
    {
        return ((ExactMoments)moments).Snapshot();
    }

    public static MeasuredStatistics<DRNumber128> Query(object moments)
    {
        return Consume(((ExactMomentsSnapshot)moments).ToStatistics128());
    }

    public static MeasuredStatistics<DRNumber128> ReuseMoments(object moments, DRNumber128[] x, DRNumber128[] y)
    {
        var state = (ExactMoments)moments;
        state.Clear();
        state.AddRange(x, y);
        return Query(state.Snapshot());
    }

    public static MeasuredStatistics<DRNumber128> AppendMoments(object moments, DRNumber128[] x, DRNumber128[] y)
    {
        var state = (ExactMoments)moments;
        state.Clear();
        int half = x.Length / 2;
        state.AddRange(x.AsSpan(0, half), y.AsSpan(0, half));
        state.AddRange(x.AsSpan(half), y.AsSpan(half));
        return Query(state.Snapshot());
    }

    public static MeasuredStatistics<DRNumber128> MergeMoments(object left, object right)
    {
        var state = new ExactMoments();
        state.Merge((ExactMoments)left);
        state.Merge((ExactMoments)right);
        return Query(state.Snapshot());
    }

    public static DRNumber128 Parse(string text) => DRNumber128.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
    public static string Write(DRNumber128 value) => System.Text.Json.JsonSerializer.Serialize(value);

    private static MeasuredStatistics<DRNumber128> Consume(BatchStatistics<DRNumber128> result) => new(result.MeanX, result.MeanY,
        result.PopulationVarianceX, result.PopulationVarianceY, result.PopulationCovariance,
        result.SampleVarianceX!.Value, result.SampleVarianceY!.Value, result.SampleCovariance!.Value,
        result.FitLine!.Value.Slope, result.FitLine.Value.ValueAtFirstX);

}

[MemoryDiagnoser]
public class WidthAccumulator
{
    private DRNumber128[] values = [];
    private readonly ExactAccumulator reusable = new(), ready = new(), source = new(), clearState = new();
    private BigInteger large;

    [GlobalSetup]
    public void Setup()
    {
        values = Enumerable.Range(0, 256).Select(i => DRNumber128.FromBigInteger(
            BigInteger.One << (24 * (i % 80)))).ToArray();
        foreach (var value in values)
        {
            ready.Add(value);
            source.Add(value);
            clearState.Add(value);
        }

        large = (BigInteger.One << 360) + 1;
    }

    [Benchmark] public ExactAccumulator Construct() => new();

    [Benchmark]
    public bool ClearReused()
    {
        clearState.Clear();
        return clearState.IsZero;
    }

    [Benchmark]
    public bool FreshPromoted()
    {
        var state = new ExactAccumulator();
        foreach (var value in values) state.Add(value);
        return state.IsWide;
    }

    [Benchmark]
    public bool ReusedPromoted()
    {
        reusable.Clear();
        foreach (var value in values) reusable.Add(value);
        return reusable.IsWide;
    }

    [Benchmark]
    public bool FractionFallback()
    {
        reusable.Clear();
        reusable.AddFraction(large, large + 2);
        reusable.AddFraction(large, large + 4);
        return reusable.IsWide;
    }

    [Benchmark] public (BigInteger, BigInteger) Export() => ready.ToFraction();

    [Benchmark] public DRNumber128 Encode128() => ready.ToDRNumber128();

    [Benchmark]
    public bool MergePromoted()
    {
        reusable.Clear();
        reusable.Merge(source);
        return reusable.IsWide;
    }
}
