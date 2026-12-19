namespace DRNumber;

public readonly partial struct DRNumber128
{
    /// <summary>Sums the exact stored values and rounds the final result once. An empty span returns zero.</summary>
    public static DRNumber128 Sum(ReadOnlySpan<DRNumber128> values, Rounding rounding = Rounding.BestFraction)
    {
        var prefix = ExactBatch.SumPrefix(values, out int used);
        if (used == values.Length) return EncodeSubtotal(prefix, rounding);
        var state = new ExactAccumulator();
        prefix.AddTo(state);
        ExactBatch.AddTail(state, values[used..]);
        return state.ToDRNumber128(rounding);
    }

    /// <summary>Accumulates exact products and rounds once. The spans must have equal lengths.</summary>
    public static DRNumber128 DotProduct(ReadOnlySpan<DRNumber128> x, ReadOnlySpan<DRNumber128> y,
        Rounding rounding = Rounding.BestFraction)
    {
        var prefix = ExactBatch.DotPrefix(x, y, out int used);
        if (used == x.Length) return EncodeSubtotal(prefix, rounding);
        var state = new ExactAccumulator();
        prefix.AddTo(state);
        ExactBatch.DotTail(state, x[used..], y[used..]);
        return state.ToDRNumber128(rounding);
    }


    /// <summary>Sums exact stored values with cooperative cancellation and rounds the complete result once.</summary>
    public static DRNumber128 Sum(ReadOnlySpan<DRNumber128> values, Rounding rounding, CancellationToken cancellationToken)
    {
        if (!cancellationToken.CanBeCanceled) return Sum(values, rounding);
        var state = new ExactAccumulator();
        for (int offset = 0; offset < values.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int length = Math.Min(64, values.Length - offset);
            state.AddRange(values.Slice(offset, length));
            offset += length;
        }
        cancellationToken.ThrowIfCancellationRequested();
        var result = state.ToDRNumber128(rounding);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    /// <summary>Accumulates exact products with cooperative cancellation and rounds the complete result once.</summary>
    public static DRNumber128 DotProduct(ReadOnlySpan<DRNumber128> x, ReadOnlySpan<DRNumber128> y,
        Rounding rounding, CancellationToken cancellationToken)
    {
        if (!cancellationToken.CanBeCanceled) return DotProduct(x, y, rounding);
        ExactBatch.EqualLengths(x.Length, y.Length);
        var state = new ExactAccumulator();
        for (int offset = 0; offset < x.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int length = Math.Min(64, x.Length - offset);
            state.AddProducts(x.Slice(offset, length), y.Slice(offset, length));
            offset += length;
        }
        cancellationToken.ThrowIfCancellationRequested();
        var result = state.ToDRNumber128(rounding);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    /// <summary>Returns the exact sum when it is representable.</summary>
    public static bool TrySumExact(ReadOnlySpan<DRNumber128> values, out DRNumber128 result)
    {
        var prefix = ExactBatch.SumPrefix(values, out int used);
        if (used == values.Length)
        {
            var (n, d) = prefix.ToFraction();
            return TryFromFractionExact(n, d, out result);
        }
        var state = new ExactAccumulator();
        prefix.AddTo(state);
        ExactBatch.AddTail(state, values[used..]);
        return state.TryToDRNumber128Exact(out result);
    }

    /// <summary>Returns the exact dot product when it is representable. The spans must have equal lengths.</summary>
    public static bool TryDotProductExact(ReadOnlySpan<DRNumber128> x, ReadOnlySpan<DRNumber128> y, out DRNumber128 result)
    {
        var prefix = ExactBatch.DotPrefix(x, y, out int used);
        if (used == x.Length)
        {
            var (n, d) = prefix.ToFraction();
            return TryFromFractionExact(n, d, out result);
        }
        var state = new ExactAccumulator();
        prefix.AddTo(state);
        ExactBatch.DotTail(state, x[used..], y[used..]);
        return state.TryToDRNumber128Exact(out result);
    }

    private static DRNumber128 EncodeSubtotal(ExactBatch.Subtotal subtotal, Rounding rounding)
    {
        if (subtotal.Ticks == 0) return Zero;
        var (magnitude, denominator, exponent) = subtotal.Normalized();
        if (!Baseline && TryEncodeAccumulated(subtotal.Ticks < 0, magnitude, denominator, exponent,
            rounding, out var value))
            return value;
        var (n, d) = subtotal.ToFraction();
        return FromFraction(n, d, rounding);
    }
}
