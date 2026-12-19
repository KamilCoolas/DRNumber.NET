using System.Numerics;

namespace DRNumber;

/// <summary>Inclusive structural bounds for a controlled exact stream.</summary>
public sealed class ExactResourceLimits
{
    /// <summary>Creates explicit limits. Zero is restrictive; negative arguments are invalid.</summary>
    public ExactResourceLimits(long maxCount, int maxNumeratorBits, int maxDenominatorBits,
        int maxIntermediateBits, long maxStateBits)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxCount);
        ArgumentOutOfRangeException.ThrowIfNegative(maxNumeratorBits);
        ArgumentOutOfRangeException.ThrowIfNegative(maxDenominatorBits);
        ArgumentOutOfRangeException.ThrowIfNegative(maxIntermediateBits);
        ArgumentOutOfRangeException.ThrowIfNegative(maxStateBits);
        MaxCount = maxCount;
        MaxNumeratorBits = maxNumeratorBits;
        MaxDenominatorBits = maxDenominatorBits;
        MaxIntermediateBits = maxIntermediateBits;
        MaxStateBits = maxStateBits;
    }

    /// <summary>Maximum accepted element or pair count, including merged elements.</summary>
    public long MaxCount { get; }
    /// <summary>Maximum reduced numerator magnitude bit length per total.</summary>
    public int MaxNumeratorBits { get; }
    /// <summary>Maximum reduced positive denominator bit length per total.</summary>
    public int MaxDenominatorBits { get; }
    /// <summary>Maximum estimated bit length of each integer in a candidate update.</summary>
    public int MaxIntermediateBits { get; }
    /// <summary>Maximum sum of reduced numerator and denominator bit lengths across stored totals.</summary>
    public long MaxStateBits { get; }
}

/// <summary>Outcome of a batch. Processed counts only the accepted prefix of this invocation.</summary>
/// <param name="Status">Outcome of this invocation.</param>
/// <param name="Processed">Number of elements committed during this invocation.</param>
public readonly record struct ExactBatchResult(DRNumberOperationStatus Status, int Processed);

internal static class ControlledFraction
{
    internal static long Bits(BigInteger value) => BigInteger.Abs(value).GetBitLength();
    internal static long Size(MomentFraction value) => Bits(value.N) + Bits(value.D);

    internal static bool TryFrom<T>(T value, ExactResourceLimits limits, out MomentFraction fraction) where T : struct
    {
        bool negative;
        UInt128 n;
        ulong denominator;
        int scale;
        if (typeof(T) == typeof(DRNumber64))
        {
            ((DRNumber64)(object)value).Parts(out negative, out ulong compact, out denominator, out scale);
            n = compact;
        }
        else ((DRNumber128)(object)value).Parts(out negative, out n, out denominator, out scale);
        fraction = MomentFraction.Zero;
        if (n == 0) return limits.MaxIntermediateBits >= 1;
        UInt128 d = denominator;
        BinaryQuotient.Normalize(ref n, ref d, ref scale);
        if (d != 1) FixedWidth.Reduce(ref n, ref d);
        if (FixedWidth.Length(n) + Math.Max(0, scale) > limits.MaxIntermediateBits ||
            FixedWidth.Length(d) + Math.Max(0, -scale) > limits.MaxIntermediateBits) return false;
        BigInteger numerator = (BigInteger)n << Math.Max(0, scale);
        BigInteger divisor = (BigInteger)d << Math.Max(0, -scale);
        fraction = new(negative ? -numerator : numerator, divisor);
        return true;
    }

    internal static bool Fits(MomentFraction value, ExactResourceLimits limits) =>
        Bits(value.N) <= limits.MaxNumeratorBits && Bits(value.D) <= limits.MaxDenominatorBits;

    internal static bool Admits(MomentFraction value, ExactResourceLimits limits) =>
        Bits(value.N) <= limits.MaxIntermediateBits && Bits(value.D) <= limits.MaxIntermediateBits;

    private static MomentFraction Reduce(BigInteger n, BigInteger d)
    {
        if (n.IsZero) return MomentFraction.Zero;
        var gcd = BigInteger.GreatestCommonDivisor(n, d);
        return gcd.IsOne ? new(n, d) : new(n / gcd, d / gcd);
    }

    internal static bool TryProduct(MomentFraction a, MomentFraction b, ExactResourceLimits limits, out MomentFraction result)
    {
        result = default;
        if (!Admits(a, limits) || !Admits(b, limits)) return false;
        if (a.N.IsZero || b.N.IsZero) { result = MomentFraction.Zero; return true; }
        if (Bits(a.N) + Bits(b.N) > limits.MaxIntermediateBits ||
            Bits(a.D) + Bits(b.D) > limits.MaxIntermediateBits) return false;
        result = Reduce(a.N * b.N, a.D * b.D);
        return true;
    }

    internal static bool TryAdd(MomentFraction a, MomentFraction b, ExactResourceLimits limits, out MomentFraction result)
    {
        result = default;
        if (!Admits(a, limits) || !Admits(b, limits)) return false;
        if (a.N.IsZero) result = b;
        else if (b.N.IsZero) result = a;
        else
        {
            var gcd = BigInteger.GreatestCommonDivisor(a.D, b.D);
            var left = b.D / gcd;
            var right = a.D / gcd;
            long leftBits = Bits(a.N) + (left.IsOne ? 0 : Bits(left));
            long rightBits = Bits(b.N) + (right.IsOne ? 0 : Bits(right));
            if (Math.Max(leftBits, rightBits) + 1 > limits.MaxIntermediateBits ||
                Bits(a.D) + (left.IsOne ? 0 : Bits(left)) > limits.MaxIntermediateBits) return false;
            result = Reduce(a.N * left + b.N * right, a.D * left);
        }
        return Fits(result, limits);
    }

    internal static DRNumberOperationStatus Start(long count, long extra, ExactResourceLimits limits, CancellationToken token)
    {
        if (token.IsCancellationRequested) return DRNumberOperationStatus.Cancelled;
        return extra > limits.MaxCount - count ? DRNumberOperationStatus.BudgetExceeded : DRNumberOperationStatus.Success;
    }
}

/// <summary>Opt-in exact accumulator with atomic element updates and structural limits.</summary>
/// <remarks>Each instance requires exclusive access. Batch operations commit an accepted prefix.</remarks>
public sealed class ControlledExactAccumulator
{
    private MomentFraction sum = MomentFraction.Zero;

    /// <summary>Creates an empty controlled accumulator.</summary>
    public ControlledExactAccumulator(ExactResourceLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        Limits = limits;
    }

    /// <summary>Immutable limits of this stream.</summary>
    public ExactResourceLimits Limits { get; }
    /// <summary>Number of accepted elements, including zeros and products.</summary>
    public long Count { get; private set; }
    /// <summary>Exact immutable fraction of the current committed state.</summary>
    public (BigInteger N, BigInteger D) ToFraction() => (sum.N, sum.D);
    /// <summary>Current sum of numerator and denominator bit lengths.</summary>
    public long StateBits => ControlledFraction.Size(sum);
    /// <summary>Discards the state and count; the instance can be reused.</summary>
    public void Clear() { sum = MomentFraction.Zero; Count = 0; }

    /// <summary>Attempts to add one stored value, atomically.</summary>
    public DRNumberOperationStatus TryAdd(DRNumber64 value, CancellationToken cancellationToken = default) =>
        Add(value, cancellationToken);
    /// <summary>Attempts to add one stored value, atomically.</summary>
    public DRNumberOperationStatus TryAdd(DRNumber128 value, CancellationToken cancellationToken = default) =>
        Add(value, cancellationToken);
    /// <summary>Attempts to add one exact product, atomically.</summary>
    public DRNumberOperationStatus TryAddProduct(DRNumber64 x, DRNumber64 y, CancellationToken cancellationToken = default) =>
        Product(x, y, cancellationToken);
    /// <summary>Attempts to add one exact product, atomically.</summary>
    public DRNumberOperationStatus TryAddProduct(DRNumber128 x, DRNumber128 y, CancellationToken cancellationToken = default) =>
        Product(x, y, cancellationToken);

    private DRNumberOperationStatus Add<T>(T value, CancellationToken token) where T : struct
    {
        var status = ControlledFraction.Start(Count, 1, Limits, token);
        if (status != DRNumberOperationStatus.Success) return status;
        return ControlledFraction.TryFrom(value, Limits, out var term) ? Commit(term, 1, token) : DRNumberOperationStatus.BudgetExceeded;
    }

    private DRNumberOperationStatus Product<T>(T x, T y, CancellationToken token) where T : struct
    {
        var status = ControlledFraction.Start(Count, 1, Limits, token);
        if (status != DRNumberOperationStatus.Success) return status;
        return ControlledFraction.TryFrom(x, Limits, out var a) && ControlledFraction.TryFrom(y, Limits, out var b) &&
            ControlledFraction.TryProduct(a, b, Limits, out var term)
            ? Commit(term, 1, token) : DRNumberOperationStatus.BudgetExceeded;
    }

    private DRNumberOperationStatus Commit(MomentFraction term, long count, CancellationToken token)
    {
        if (!ControlledFraction.TryAdd(sum, term, Limits, out var candidate) || ControlledFraction.Size(candidate) > Limits.MaxStateBits)
            return DRNumberOperationStatus.BudgetExceeded;
        if (token.IsCancellationRequested) return DRNumberOperationStatus.Cancelled;
        sum = candidate;
        Count += count;
        return DRNumberOperationStatus.Success;
    }

    /// <summary>Attempts to merge the entire source, including its count. Self-merge is allowed.</summary>
    public DRNumberOperationStatus TryMerge(ControlledExactAccumulator source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var status = ControlledFraction.Start(Count, source.Count, Limits, cancellationToken);
        if (status != DRNumberOperationStatus.Success || source.Count == 0) return status;
        return Commit(source.sum, source.Count, cancellationToken);
    }

    /// <summary>Attempts to append a prefix of stored values.</summary>
    public ExactBatchResult TryAddRange(ReadOnlySpan<DRNumber64> values, CancellationToken cancellationToken = default) =>
        Batch(values, default, false, cancellationToken);
    /// <summary>Attempts to append a prefix of stored values.</summary>
    public ExactBatchResult TryAddRange(ReadOnlySpan<DRNumber128> values, CancellationToken cancellationToken = default) =>
        Batch(values, default, false, cancellationToken);
    /// <summary>Attempts to append a prefix of exact products of equal-length spans.</summary>
    public ExactBatchResult TryAddProducts(ReadOnlySpan<DRNumber64> x, ReadOnlySpan<DRNumber64> y, CancellationToken cancellationToken = default) =>
        Batch(x, y, true, cancellationToken);
    /// <summary>Attempts to append a prefix of exact products of equal-length spans.</summary>
    public ExactBatchResult TryAddProducts(ReadOnlySpan<DRNumber128> x, ReadOnlySpan<DRNumber128> y, CancellationToken cancellationToken = default) =>
        Batch(x, y, true, cancellationToken);

    private ExactBatchResult Batch<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, bool products, CancellationToken token) where T : struct
    {
        if (products) ExactBatch.EqualLengths(x.Length, y.Length);
        if (token.IsCancellationRequested) return new(DRNumberOperationStatus.Cancelled, 0);
        for (int i = 0; i < x.Length; i++)
        {
            var status = products ? Product(x[i], y[i], token) : Add(x[i], token);
            if (status != DRNumberOperationStatus.Success) return new(status, i);
        }
        return new(DRNumberOperationStatus.Success, x.Length);
    }

    /// <summary>Rounds the current committed sum once to DRNumber64.</summary>
    public DRNumber64 ToDRNumber64(Rounding rounding = Rounding.BestFraction) => DRNumber64.FromFraction(sum.N, sum.D, rounding);
    /// <summary>Rounds the current committed sum once to DRNumber128.</summary>
    public DRNumber128 ToDRNumber128(Rounding rounding = Rounding.BestFraction) => DRNumber128.FromFraction(sum.N, sum.D, rounding);

    /// <summary>Attempts to encode the committed sum once, observing cancellation before and after encoding.</summary>
    public DRNumberOperationStatus TryToDRNumber64(Rounding rounding, out DRNumber64 result,
        CancellationToken cancellationToken = default) => Finish(() => ToDRNumber64(rounding), cancellationToken, out result);

    /// <summary>Attempts to encode the committed sum once, observing cancellation before and after encoding.</summary>
    public DRNumberOperationStatus TryToDRNumber128(Rounding rounding, out DRNumber128 result,
        CancellationToken cancellationToken = default) => Finish(() => ToDRNumber128(rounding), cancellationToken, out result);

    internal static DRNumberOperationStatus Finish<T>(Func<T> encode, CancellationToken token, out T result) where T : struct
    {
        result = default;
        if (token.IsCancellationRequested) return DRNumberOperationStatus.Cancelled;
        try
        {
            var candidate = encode();
            if (token.IsCancellationRequested) return DRNumberOperationStatus.Cancelled;
            result = candidate;
            return DRNumberOperationStatus.Success;
        }
        catch (OverflowException) { return DRNumberOperationStatus.OutOfRange; }
    }

}

/// <summary>Controlled paired exact moments with atomic pair and merge updates.</summary>
/// <remarks>Each instance requires exclusive access. Snapshots can be shared after construction.</remarks>
public sealed class ControlledExactMoments
{
    private MomentFraction x = MomentFraction.Zero, y = MomentFraction.Zero, xx = MomentFraction.Zero,
        yy = MomentFraction.Zero, xy = MomentFraction.Zero, first = MomentFraction.Zero;

    /// <summary>Creates an empty stream with immutable limits.</summary>
    public ControlledExactMoments(ExactResourceLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        Limits = limits;
    }

    /// <summary>Immutable limits for this stream.</summary>
    public ExactResourceLimits Limits { get; }
    /// <summary>Count of accepted pairs.</summary>
    public long Count { get; private set; }
    /// <summary>Sum of reduced bit lengths of all five moment totals and the first x coordinate.</summary>
    public long StateBits => Size(x, y, xx, yy, xy, first);
    /// <summary>Discards all totals and the count.</summary>
    public void Clear() { x = y = xx = yy = xy = first = MomentFraction.Zero; Count = 0; }
    /// <summary>Returns an immutable snapshot of the accepted pairs.</summary>
    public ExactMomentsSnapshot Snapshot() => new(Count, first, x, y, xx, yy, xy);

    /// <summary>Attempts to atomically add a pair of stored values.</summary>
    public DRNumberOperationStatus TryAdd(DRNumber64 x, DRNumber64 y, CancellationToken cancellationToken = default) =>
        Add(x, y, cancellationToken);
    /// <summary>Attempts to atomically add a pair of stored values.</summary>
    public DRNumberOperationStatus TryAdd(DRNumber128 x, DRNumber128 y, CancellationToken cancellationToken = default) =>
        Add(x, y, cancellationToken);
    /// <summary>Attempts to add an accepted prefix of equal-length spans.</summary>
    public ExactBatchResult TryAddRange(ReadOnlySpan<DRNumber64> x, ReadOnlySpan<DRNumber64> y, CancellationToken cancellationToken = default) =>
        Batch(x, y, cancellationToken);
    /// <summary>Attempts to add an accepted prefix of equal-length spans.</summary>
    public ExactBatchResult TryAddRange(ReadOnlySpan<DRNumber128> x, ReadOnlySpan<DRNumber128> y, CancellationToken cancellationToken = default) =>
        Batch(x, y, cancellationToken);

    private DRNumberOperationStatus Add<T>(T vx, T vy, CancellationToken token) where T : struct
    {
        var status = ControlledFraction.Start(Count, 1, Limits, token);
        if (status != DRNumberOperationStatus.Success) return status;
        if (!ControlledFraction.TryFrom(vx, Limits, out var a) ||
            !ControlledFraction.TryFrom(vy, Limits, out var b) ||
            !ControlledFraction.TryProduct(a, a, Limits, out var aa) ||
            !ControlledFraction.TryProduct(b, b, Limits, out var bb) ||
            !ControlledFraction.TryProduct(a, b, Limits, out var ab)) return DRNumberOperationStatus.BudgetExceeded;
        return Commit(a, b, aa, bb, ab, a, 1, token);
    }

    private ExactBatchResult Batch<T>(ReadOnlySpan<T> xs, ReadOnlySpan<T> ys, CancellationToken token) where T : struct
    {
        ExactBatch.EqualLengths(xs.Length, ys.Length);
        if (token.IsCancellationRequested) return new(DRNumberOperationStatus.Cancelled, 0);
        for (int i = 0; i < xs.Length; i++)
        {
            var status = Add(xs[i], ys[i], token);
            if (status != DRNumberOperationStatus.Success) return new(status, i);
        }
        return new(DRNumberOperationStatus.Success, xs.Length);
    }

    /// <summary>Attempts to merge the entire source. Self-merge is allowed.</summary>
    public DRNumberOperationStatus TryMerge(ControlledExactMoments source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var status = ControlledFraction.Start(Count, source.Count, Limits, cancellationToken);
        if (status != DRNumberOperationStatus.Success || source.Count == 0) return status;
        return Commit(source.x, source.y, source.xx, source.yy, source.xy, source.first, source.Count, cancellationToken);
    }

    private static long Size(MomentFraction a, MomentFraction b, MomentFraction aa, MomentFraction bb,
        MomentFraction ab, MomentFraction first) => ControlledFraction.Size(a) + ControlledFraction.Size(b) +
        ControlledFraction.Size(aa) + ControlledFraction.Size(bb) + ControlledFraction.Size(ab) + ControlledFraction.Size(first);

    private DRNumberOperationStatus Commit(MomentFraction a, MomentFraction b, MomentFraction aa,
        MomentFraction bb, MomentFraction ab, MomentFraction firstValue, long count, CancellationToken token)
    {
        var newFirst = Count == 0 ? firstValue : first;
        if (!ControlledFraction.Fits(newFirst, Limits) || !ControlledFraction.Admits(newFirst, Limits) ||
            !ControlledFraction.TryAdd(x, a, Limits, out var nextX) ||
            !ControlledFraction.TryAdd(y, b, Limits, out var nextY) ||
            !ControlledFraction.TryAdd(xx, aa, Limits, out var nextXX) ||
            !ControlledFraction.TryAdd(yy, bb, Limits, out var nextYY) ||
            !ControlledFraction.TryAdd(xy, ab, Limits, out var nextXY) ||
            Size(nextX, nextY, nextXX, nextYY, nextXY, newFirst) > Limits.MaxStateBits)
            return DRNumberOperationStatus.BudgetExceeded;
        if (token.IsCancellationRequested) return DRNumberOperationStatus.Cancelled;
        (x, y, xx, yy, xy, first) = (nextX, nextY, nextXX, nextYY, nextXY, newFirst);
        Count += count;
        return DRNumberOperationStatus.Success;
    }
}
