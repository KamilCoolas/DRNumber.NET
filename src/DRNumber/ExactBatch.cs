using System.Numerics;
using System.Runtime.CompilerServices;

namespace DRNumber;

internal static class ExactBatch
{
    internal readonly record struct Subtotal(Int128 Ticks, UInt128 Denominator, int Exponent)
    {
        internal UInt128 Magnitude => (UInt128)Int128.Abs(Ticks);

        internal (BigInteger N, BigInteger D) ToFraction() => Ticks == 0 ? (BigInteger.Zero, BigInteger.One) :
            ((BigInteger)Ticks << Math.Max(0, Exponent), (BigInteger)Denominator << Math.Max(0, -Exponent));

        internal void AddTo(ExactAccumulator state) => state.AddTerm(Ticks < 0, Magnitude, Denominator, Exponent);

        internal (UInt128 N, UInt128 D, int E) Normalized()
        {
            UInt128 n = Magnitude;
            int tn = (int)UInt128.TrailingZeroCount(n);
            int td = (int)UInt128.TrailingZeroCount(Denominator);
            return (n >> tn, Denominator >> td, Exponent + tn - td);
        }
    }

    internal struct Grid
    {
        private const ulong MaxTick = (1UL << 46) - 1;
        private ulong denominator;
        internal readonly ulong Denominator => denominator == 0 ? 1UL : denominator;
        internal int Exponent { get; private set; }

        internal readonly Subtotal Scale(Int128 ticks) => new(ticks, Denominator, Exponent);

        internal readonly Subtotal ScaleProduct(Int128 ticks, Grid other) =>
            new(ticks, (UInt128)Denominator * other.Denominator, Exponent + other.Exponent);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool TryTicks<T>(T value, out long ticks) where T : struct
        {
            Read(value, out bool negative, out var n, out ulong d, out int e);
            ticks = 0;
            if (n == 0) return true;
            if (denominator == 0)
            {
                denominator = d;
                Exponent = e + (int)UInt128.TrailingZeroCount(n);
            }
            ulong factor = 1;
            if (d != denominator)
            {
                if (d == 1) factor = denominator;
                else
                {
                    if (denominator % d != 0) return false;
                    factor = denominator / d;
                }
            }

            int shift = e - Exponent;
            if (shift < 0)
            {
                if (shift <= -128) return false;
                var unscaled = n >> -shift;
                if ((unscaled << -shift) != n || unscaled > MaxTick) return false;
                n = unscaled;
            }
            else
            {
                if (shift >= 46 || n > (MaxTick >> shift)) return false;
                n <<= shift;
            }

            if (factor != 1)
            {
                n *= factor;
                if (n > MaxTick) return false;
            }
            ticks = negative ? -(long)n : (long)n;
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void Read<T>(T value, out bool negative, out UInt128 n, out ulong d, out int e) where T : struct
        {
            if (typeof(T) == typeof(DRNumber64))
            {
                ((DRNumber64)(object)value).Parts(out negative, out ulong narrow, out d, out e);
                n = narrow;
            }
            else
                ((DRNumber128)(object)value).Parts(out negative, out n, out d, out e);
        }
    }

    // Each tick uses fewer than 46 magnitude bits, and a span has fewer than
    // 2^31 terms. Products and their exact signed subtotals fit in Int128.
    internal static Subtotal SumPrefix<T>(ReadOnlySpan<T> values, out int used) where T : struct
    {
        Grid grid = default;
        Int128 sum = 0;
        for (used = 0; used < values.Length; used++)
        {
            if (!grid.TryTicks(values[used], out long ticks)) break;
            sum += ticks;
        }
        return grid.Scale(sum);
    }

    internal static Subtotal DotPrefix<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, out int used) where T : struct
    {
        EqualLengths(x.Length, y.Length);
        Grid gx = default, gy = default;
        Int128 sum = 0;
        for (used = 0; used < x.Length; used++)
        {
            if (!gx.TryTicks(x[used], out long tx) || !gy.TryTicks(y[used], out long ty)) break;
            sum += (Int128)tx * ty;
        }
        return gx.ScaleProduct(sum, gy);
    }

    internal static void EqualLengths(int x, int y)
    {
        if (x != y) throw new ArgumentException("The spans must have the same length.");
    }

    internal static void AddTail<T>(ExactAccumulator state, ReadOnlySpan<T> values) where T : struct
    {
        foreach (T value in values) Add(state, value);
    }

    internal static void DotTail<T>(ExactAccumulator state, ReadOnlySpan<T> x, ReadOnlySpan<T> y) where T : struct
    {
        for (int i = 0; i < x.Length; i++) AddProduct(state, x[i], y[i]);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Add<T>(ExactAccumulator state, T value) where T : struct
    {
        if (typeof(T) == typeof(DRNumber64))
            state.Add((DRNumber64)(object)value);
        else
            state.Add((DRNumber128)(object)value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void AddProduct<T>(ExactAccumulator state, T x, T y) where T : struct
    {
        if (typeof(T) == typeof(DRNumber64))
            state.AddProduct((DRNumber64)(object)x, (DRNumber64)(object)y);
        else
            state.AddProduct((DRNumber128)(object)x, (DRNumber128)(object)y);
    }
}
