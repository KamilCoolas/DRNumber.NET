namespace DRNumber;

/// <summary>Statistics on stored DRNumber64 values with one rounding per output.</summary>
/// <remarks>Standalone variance, covariance and fit share exact 128-bit cores. Summarize reads DRNumber64 spans directly.</remarks>
public static class Statistics64
{
    /// <summary>Computes shared paired statistics for equal-length, non-empty spans.</summary>
    public static BatchStatistics<DRNumber64> Summarize(ReadOnlySpan<DRNumber64> x, ReadOnlySpan<DRNumber64> y,
        Rounding rounding = Rounding.BestFraction)
    {
        if (x.IsEmpty) throw new ArgumentException("At least one pair is required.", nameof(x));
        return ExactMoments.Capture(x, y).ToStatistics64(rounding);
    }


    /// <summary>Computes complete paired statistics with cooperative cancellation between batches.</summary>
    public static BatchStatistics<DRNumber64> Summarize(ReadOnlySpan<DRNumber64> x, ReadOnlySpan<DRNumber64> y,
        Rounding rounding, CancellationToken cancellationToken)
    {
        if (!cancellationToken.CanBeCanceled) return Summarize(x, y, rounding);
        ExactBatch.EqualLengths(x.Length, y.Length);
        if (x.IsEmpty) throw new ArgumentException("At least one pair is required.", nameof(x));
        var state = new ExactMoments();
        for (int offset = 0; offset < x.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int length = Math.Min(64, x.Length - offset);
            state.AddRange(x.Slice(offset, length), y.Slice(offset, length));
            offset += length;
        }
        cancellationToken.ThrowIfCancellationRequested();
        var result = state.Snapshot().ToStatistics64(rounding);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    /// <summary>Arithmetic mean with one rounding.</summary>
    public static DRNumber64 Mean(ReadOnlySpan<DRNumber64> values, Rounding rounding = Rounding.BestFraction)
    {
        if (values.IsEmpty) throw new ArgumentException("At least one value is required.",nameof(values));
        var accumulator=new ExactAccumulator();
        foreach (var value in values) accumulator.Add(value);
        var (n,d)=accumulator.ToFraction();
        return n.IsZero ? default : DRNumber64.FromFraction(n,d*values.Length,rounding);
    }

    /// <summary>Population variance, with division by the count.</summary>
    public static DRNumber64 PopulationVariance(ReadOnlySpan<DRNumber64> values, Rounding rounding = Rounding.BestFraction)
    {
        if (values.IsEmpty) throw new ArgumentException("At least one value is required.",nameof(values));
        return Statistics128.VarianceExact(Widen(values),false).To64(rounding);
    }

    /// <summary>Sample variance, with division by count minus one.</summary>
    public static DRNumber64 SampleVariance(ReadOnlySpan<DRNumber64> values, Rounding rounding = Rounding.BestFraction)
    {
        if (values.Length<2) throw new ArgumentException("At least two values are required.",nameof(values));
        return Statistics128.VarianceExact(Widen(values),true).To64(rounding);
    }

    /// <summary>Population covariance, with division by the count.</summary>
    public static DRNumber64 PopulationCovariance(ReadOnlySpan<DRNumber64> x,ReadOnlySpan<DRNumber64> y,
        Rounding rounding = Rounding.BestFraction)
    {
        if (x.IsEmpty || x.Length!=y.Length) throw new ArgumentException("Two equal-length non-empty spans are required.");
        return Statistics128.CovarianceExact(Widen(x),Widen(y),false).To64(rounding);
    }

    /// <summary>Sample covariance, with division by count minus one.</summary>
    public static DRNumber64 SampleCovariance(ReadOnlySpan<DRNumber64> x,ReadOnlySpan<DRNumber64> y,
        Rounding rounding = Rounding.BestFraction)
    {
        if (x.Length<2 || x.Length!=y.Length) throw new ArgumentException("Two equal-length spans with at least two samples are required.");
        return Statistics128.CovarianceExact(Widen(x),Widen(y),true).To64(rounding);
    }

    /// <summary>Ordinary least squares with an intercept, returned at the first x coordinate.</summary>
    /// <exception cref="ArithmeticException">The stored x values have zero variance.</exception>
    public static (DRNumber64 Slope, DRNumber64 ValueAtFirstX) FitLine(
        ReadOnlySpan<DRNumber64> x, ReadOnlySpan<DRNumber64> y, Rounding rounding = Rounding.BestFraction)
    {
        var (slope,value)=Statistics128.FitExact(Widen(x),Widen(y));
        return (slope.To64(rounding),value.To64(rounding));
    }

    static DRNumber128[] Widen(ReadOnlySpan<DRNumber64> values)
    {
        var result=new DRNumber128[values.Length];
        for (int i=0;i<values.Length;i++) result[i]=DRNumber128.FromDRNumber64(values[i]);
        return result;
    }
}
