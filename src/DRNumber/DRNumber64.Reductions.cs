namespace DRNumber;

public readonly partial struct DRNumber64
{
    /// <summary>Sums the exact stored values and rounds the final result once. An empty span returns zero.</summary>
    public static DRNumber64 Sum(ReadOnlySpan<DRNumber64> values, Rounding rounding = Rounding.BestFraction)
    {
        var prefix = ExactBatch.SumPrefix(values, out int used);
        if (used == values.Length) return EncodeSubtotal(prefix, rounding);
        var state = new ExactAccumulator();
        prefix.AddTo(state);
        ExactBatch.AddTail(state, values[used..]);
        return state.ToDRNumber64(rounding);
    }

    /// <summary>Accumulates exact products and rounds once. The spans must have equal lengths.</summary>
    public static DRNumber64 DotProduct(ReadOnlySpan<DRNumber64> x, ReadOnlySpan<DRNumber64> y,
        Rounding rounding = Rounding.BestFraction)
    {
        var prefix = ExactBatch.DotPrefix(x, y, out int used);
        if (used == x.Length) return EncodeSubtotal(prefix, rounding);
        var state = new ExactAccumulator();
        prefix.AddTo(state);
        ExactBatch.DotTail(state, x[used..], y[used..]);
        return state.ToDRNumber64(rounding);
    }

    /// <summary>Returns the exact sum when it is representable.</summary>
    public static bool TrySumExact(ReadOnlySpan<DRNumber64> values, out DRNumber64 result)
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
        return state.TryToDRNumber64Exact(out result);
    }

    /// <summary>Returns the exact dot product when it is representable. The spans must have equal lengths.</summary>
    public static bool TryDotProductExact(ReadOnlySpan<DRNumber64> x, ReadOnlySpan<DRNumber64> y, out DRNumber64 result)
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
        return state.TryToDRNumber64Exact(out result);
    }

    private static DRNumber64 EncodeSubtotal(ExactBatch.Subtotal subtotal, Rounding rounding)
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
