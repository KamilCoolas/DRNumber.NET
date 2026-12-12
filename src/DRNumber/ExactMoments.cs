using System.Numerics;

namespace DRNumber;

/// <summary>Owned exact paired moments. Each append observes the supplied spans in order.</summary>
/// <remarks>Instances are mutable and require exclusive access. Snapshots own immutable values.</remarks>
public sealed class ExactMoments
{
    private readonly ExactAccumulator x = new(), y = new(), xx = new(), yy = new(), xy = new();
    private MomentFraction firstX;

    /// <summary>Number of stored pairs in the stream.</summary>
    public long Count { get; private set; }

    /// <summary>Discards the data and retains any allocated accumulator capacity for reuse.</summary>
    public void Clear()
    {
        x.Clear();
        y.Clear();
        xx.Clear();
        yy.Clear();
        xy.Clear();
        firstX = default;
        Count = 0;
    }

    /// <summary>Appends equal-length spans of stored pairs.</summary>
    public void AddRange(ReadOnlySpan<DRNumber64> x, ReadOnlySpan<DRNumber64> y) => Append(x, y);

    /// <summary>Appends equal-length spans of stored pairs.</summary>
    public void AddRange(ReadOnlySpan<DRNumber128> x, ReadOnlySpan<DRNumber128> y) => Append(x, y);

    /// <summary>Appends another stream's exact state. Self-merge doubles the count and all totals.</summary>
    public void Merge(ExactMoments source)
    {
        ArgumentNullException.ThrowIfNull(source);
        long total = checked(Count + source.Count);
        if (source.Count == 0) return;
        if (Count == 0) firstX = source.firstX;
        x.Merge(source.x);
        y.Merge(source.y);
        xx.Merge(source.xx);
        yy.Merge(source.yy);
        xy.Merge(source.xy);
        Count = total;
    }

    /// <summary>Captures the exact totals and first x coordinate for independent reuse.</summary>
    public ExactMomentsSnapshot Snapshot() =>
        new(Count, firstX, Fraction(x), Fraction(y), Fraction(xx), Fraction(yy), Fraction(xy));

    private static MomentFraction Fraction(ExactAccumulator accumulator)
    {
        var (n, d) = accumulator.ToFraction();
        return new(n, d);
    }

    private void Append<T>(ReadOnlySpan<T> xs, ReadOnlySpan<T> ys) where T : struct
    {
        ExactBatch.EqualLengths(xs.Length, ys.Length);
        long total = checked(Count + xs.Length);
        if (xs.IsEmpty) return;
        if (Count == 0) firstX = StoredFraction(xs[0]);
        var prefix = ReadPrefix(xs, ys, out int used);
        AddPrefix(prefix);
        AddTail(xs[used..], ys[used..]);
        Count = total;
    }

    internal static ExactMomentsSnapshot Capture<T>(ReadOnlySpan<T> xs, ReadOnlySpan<T> ys) where T : struct
    {
        ExactBatch.EqualLengths(xs.Length, ys.Length);
        var first = xs.IsEmpty ? MomentFraction.Zero : StoredFraction(xs[0]);
        var prefix = ReadPrefix(xs, ys, out int used);
        if (used == xs.Length)
            return new(xs.Length, first, MomentFraction.From(prefix.X), MomentFraction.From(prefix.Y),
                MomentFraction.From(prefix.XX), MomentFraction.From(prefix.YY), MomentFraction.From(prefix.XY));

        var state = new ExactMoments { firstX = first, Count = xs.Length };
        state.AddPrefix(prefix);
        state.AddTail(xs[used..], ys[used..]);
        return state.Snapshot();
    }

    private static MomentFraction StoredFraction<T>(T value) where T : struct
    {
        var (n, d) = typeof(T) == typeof(DRNumber64) ? ((DRNumber64)(object)value).AsFraction() :
            ((DRNumber128)(object)value).AsFraction();
        return new(n, d);
    }

    private void AddPrefix(Prefix prefix)
    {
        prefix.X.AddTo(x);
        prefix.Y.AddTo(y);
        prefix.XX.AddTo(xx);
        prefix.YY.AddTo(yy);
        prefix.XY.AddTo(xy);
    }

    private void AddTail<T>(ReadOnlySpan<T> xs, ReadOnlySpan<T> ys) where T : struct
    {
        for (int i = 0; i < xs.Length; i++)
        {
            T vx = xs[i], vy = ys[i];
            ExactBatch.Add(x, vx);
            ExactBatch.Add(y, vy);
            ExactBatch.AddProduct(xx, vx, vx);
            ExactBatch.AddProduct(yy, vy, vy);
            ExactBatch.AddProduct(xy, vx, vy);
        }
    }

    private readonly record struct Prefix(ExactBatch.Subtotal X, ExactBatch.Subtotal Y,
        ExactBatch.Subtotal XX, ExactBatch.Subtotal YY, ExactBatch.Subtotal XY);

    private static Prefix ReadPrefix<T>(ReadOnlySpan<T> xs, ReadOnlySpan<T> ys, out int used) where T : struct
    {
        ExactBatch.Grid gx = default, gy = default;
        Int128 sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0;
        for (used = 0; used < xs.Length; used++)
        {
            if (!gx.TryTicks(xs[used], out long tx) || !gy.TryTicks(ys[used], out long ty)) break;
            sx += tx;
            sy += ty;
            sxx += (Int128)tx * tx;
            syy += (Int128)ty * ty;
            sxy += (Int128)tx * ty;
        }

        return new(gx.Scale(sx), gy.Scale(sy), gx.ScaleProduct(sxx, gx), gy.ScaleProduct(syy, gy),
            gx.ScaleProduct(sxy, gy));
    }
}

/// <summary>Exact paired totals and first x coordinate, independent of the lifetime of the input.</summary>
public sealed class ExactMomentsSnapshot
{
    private readonly MomentFraction firstX, x, y, xx, yy, xy;

    internal ExactMomentsSnapshot(long count, MomentFraction firstX, MomentFraction x,
        MomentFraction y, MomentFraction xx, MomentFraction yy, MomentFraction xy)
    {
        Count = count;
        this.firstX = count == 0 ? MomentFraction.Zero : firstX;
        this.x = x;
        this.y = y;
        this.xx = xx;
        this.yy = yy;
        this.xy = xy;
    }

    /// <summary>Number of pairs in this snapshot.</summary>
    public long Count { get; }

    /// <summary>Reduced exact sum of x coordinates.</summary>
    public (BigInteger N, BigInteger D) SumX => x.Reduced();

    /// <summary>Reduced exact sum of y coordinates.</summary>
    public (BigInteger N, BigInteger D) SumY => y.Reduced();

    /// <summary>Reduced exact sum of x squares.</summary>
    public (BigInteger N, BigInteger D) SumXX => xx.Reduced();

    /// <summary>Reduced exact sum of y squares.</summary>
    public (BigInteger N, BigInteger D) SumYY => yy.Reduced();

    /// <summary>Reduced exact sum of products.</summary>
    public (BigInteger N, BigInteger D) SumXY => xy.Reduced();

    /// <summary>The first x as a reduced fraction, or null for an empty stream.</summary>
    public (BigInteger N, BigInteger D)? FirstX => Count == 0 ? null : firstX.Reduced();

    /// <summary>Computes all defined outputs with one rounding per output to DRNumber64.</summary>
    public BatchStatistics<DRNumber64> ToStatistics64(Rounding rounding = Rounding.BestFraction) =>
        Encode<DRNumber64, Encode64>(rounding);

    /// <summary>Computes all defined outputs with one rounding per output to DRNumber128.</summary>
    public BatchStatistics<DRNumber128> ToStatistics128(Rounding rounding = Rounding.BestFraction) =>
        Encode<DRNumber128, Encode128>(rounding);

    private interface IEncode<T> where T : struct
    {
        static abstract T Round(MomentFraction fraction, Rounding rounding);
    }

    private readonly struct Encode64 : IEncode<DRNumber64>
    {
        public static DRNumber64 Round(MomentFraction f, Rounding rounding) =>
            DRNumber64.FromFraction(f.N, f.D, rounding);
    }

    private readonly struct Encode128 : IEncode<DRNumber128>
    {
        public static DRNumber128 Round(MomentFraction f, Rounding rounding) =>
            DRNumber128.FromFraction(f.N, f.D, rounding);
    }

    private BatchStatistics<T> Encode<T, TEncoder>(Rounding rounding)
        where T : struct where TEncoder : struct, IEncode<T>
    {
        if (Count == 0) throw new InvalidOperationException("At least one pair is required.");
        BigInteger count = Count;
        BigInteger population = count * count;
        BigInteger sample = count * (count - 1);
        var vx = xx.Scale(count).Subtract(x.Multiply(x));
        var vy = yy.Scale(count).Subtract(y.Multiply(y));
        var cv = xy.Scale(count).Subtract(x.Multiply(y));
        (T Slope, T ValueAtFirstX)? fit = null;
        if (!vx.N.IsZero)
        {
            var slope = cv.Divide(vx);
            var position = firstX.Scale(count).Subtract(x);
            var prediction = y.Add(slope.Multiply(position)).Divide(count);
            fit = (TEncoder.Round(slope, rounding), TEncoder.Round(prediction, rounding));
        }

        return new(Count, TEncoder.Round(x.Divide(count), rounding), TEncoder.Round(y.Divide(count), rounding),
            TEncoder.Round(vx.Divide(population), rounding), TEncoder.Round(vy.Divide(population), rounding),
            TEncoder.Round(cv.Divide(population), rounding),
            Count > 1 ? TEncoder.Round(vx.Divide(sample), rounding) : null,
            Count > 1 ? TEncoder.Round(vy.Divide(sample), rounding) : null,
            Count > 1 ? TEncoder.Round(cv.Divide(sample), rounding) : null, fit);
    }
}

/// <summary>Paired descriptive statistics rounded once per output.</summary>
/// <param name="Count">Number of pairs.</param>
/// <param name="MeanX">Mean of x.</param>
/// <param name="MeanY">Mean of y.</param>
/// <param name="PopulationVarianceX">Population variance of x.</param>
/// <param name="PopulationVarianceY">Population variance of y.</param>
/// <param name="PopulationCovariance">Population covariance of x and y.</param>
/// <param name="SampleVarianceX">Sample variance of x, or null for a singleton.</param>
/// <param name="SampleVarianceY">Sample variance of y, or null for a singleton.</param>
/// <param name="SampleCovariance">Sample covariance of x and y, or null for a singleton.</param>
/// <param name="FitLine">Slope and fitted value at the first x, or null when the x variance is zero.</param>
public readonly record struct BatchStatistics<T>(long Count, T MeanX, T MeanY, T PopulationVarianceX,
    T PopulationVarianceY, T PopulationCovariance, T? SampleVarianceX, T? SampleVarianceY, T? SampleCovariance,
    (T Slope, T ValueAtFirstX)? FitLine) where T : struct;

internal readonly record struct MomentFraction(BigInteger N, BigInteger D)
{
    internal static MomentFraction Zero => new(BigInteger.Zero, BigInteger.One);

    internal static MomentFraction From(ExactBatch.Subtotal subtotal)
    {
        if (subtotal.Ticks == 0) return Zero;
        var (n, d) = subtotal.ToFraction();
        return new(n, d);
    }

    internal (BigInteger, BigInteger) Reduced()
    {
        if (N.IsZero) return (0, 1);
        BigInteger g = BigInteger.GreatestCommonDivisor(N, D);
        return (N / g, D / g);
    }

    internal MomentFraction Scale(BigInteger value) => new(N * value, D);
    internal MomentFraction Divide(BigInteger value) => new(N, D * value);
    internal MomentFraction Divide(MomentFraction other) => new(N * other.D, D * other.N);
    internal MomentFraction Multiply(MomentFraction other) => new(N * other.N, D * other.D);

    internal MomentFraction Add(MomentFraction other) =>
        D == other.D ? new(N + other.N, D) : new(N * other.D + other.N * D, D * other.D);

    internal MomentFraction Subtract(MomentFraction other) => Add(new(-other.N, other.D));
}
