using System.Numerics;

namespace DRNumber;

/// <summary>Exact geometric predicates on stored values: the answer is never affected by rounding.</summary>
public static class Predicates
{
    // Relative bounds on the error of a double evaluation of the determinant, measured against
    // M = (|bx|+|ax|)(|cy|+|ay|) + (|by|+|ay|)(|cx|+|ax|). The analysis gives about 6u for coordinates that are
    // within u = 2^-53 of the stored value (DRNumber64) and about 12u when each has up to 3u of error (DRNumber128).
    // The constants below are several times larger than that.
    const double Bound64 = 1.0 / 281474976710656.0;      // 2^-48
    const double Bound128 = 1.0 / 17592186044416.0;      // 2^-44

    /// <summary>Sign (1, 0, -1) of (bx-ax)(cy-ay) - (by-ay)(cx-ax): positive when a, b, c turn counter-clockwise.</summary>
    public static int Orient2D(DRNumber64 ax, DRNumber64 ay, DRNumber64 bx, DRNumber64 by, DRNumber64 cx, DRNumber64 cy)
    {
        int sign = Filter(ax.Approx(), ay.Approx(), bx.Approx(), by.Approx(), cx.Approx(), cy.Approx(), Bound64);
        if (sign != Unknown) return sign;
        Span<Coord> c = stackalloc Coord[6];
        c[0] = Of(ax); c[1] = Of(ay); c[2] = Of(bx); c[3] = Of(by); c[4] = Of(cx); c[5] = Of(cy);
        if (TryExactSign(c, out sign)) return sign;
        return Slow(ax.AsFraction(), ay.AsFraction(), bx.AsFraction(), by.AsFraction(), cx.AsFraction(), cy.AsFraction());
    }

    /// <summary>Sign (1, 0, -1) of (bx-ax)(cy-ay) - (by-ay)(cx-ax): positive when a, b, c turn counter-clockwise.</summary>
    public static int Orient2D(DRNumber128 ax, DRNumber128 ay, DRNumber128 bx, DRNumber128 by, DRNumber128 cx, DRNumber128 cy)
    {
        int sign = Filter(ax.Approx(), ay.Approx(), bx.Approx(), by.Approx(), cx.Approx(), cy.Approx(), Bound128);
        if (sign != Unknown) return sign;
        Span<Coord> c = stackalloc Coord[6];
        c[0] = Of(ax); c[1] = Of(ay); c[2] = Of(bx); c[3] = Of(by); c[4] = Of(cx); c[5] = Of(cy);
        if (TryExactSign(c, out sign)) return sign;
        return Slow(ax.AsFraction(), ay.AsFraction(), bx.AsFraction(), by.AsFraction(), cx.AsFraction(), cy.AsFraction());
    }

    // Relative bounds for the in-circle filter, measured against the permanent built from |a|+|d| style sums.
    const double InCircleBound64 = 1.0 / 1099511627776.0;    // 2^-40
    const double InCircleBound128 = 1.0 / 68719476736.0;     // 2^-36

    /// <summary>Sign (1, 0, -1) of the in-circle determinant: positive when d lies inside the circle through
    /// a, b, c given in counter-clockwise order, negative when outside, zero when the four points are cocircular.
    /// The answer is never affected by rounding.</summary>
    public static int InCircle(DRNumber64 ax, DRNumber64 ay, DRNumber64 bx, DRNumber64 by,
        DRNumber64 cx, DRNumber64 cy, DRNumber64 dx, DRNumber64 dy)
    {
        int sign = InCircleFilter(ax.Approx(), ay.Approx(), bx.Approx(), by.Approx(), cx.Approx(), cy.Approx(),
            dx.Approx(), dy.Approx(), InCircleBound64);
        if (sign != Unknown) return sign;
        return InCircleExact(ax.AsFraction(), ay.AsFraction(), bx.AsFraction(), by.AsFraction(),
            cx.AsFraction(), cy.AsFraction(), dx.AsFraction(), dy.AsFraction());
    }

    /// <summary>Sign (1, 0, -1) of the in-circle determinant, see the DRNumber64 overload.</summary>
    public static int InCircle(DRNumber128 ax, DRNumber128 ay, DRNumber128 bx, DRNumber128 by,
        DRNumber128 cx, DRNumber128 cy, DRNumber128 dx, DRNumber128 dy)
    {
        int sign = InCircleFilter(ax.Approx(), ay.Approx(), bx.Approx(), by.Approx(), cx.Approx(), cy.Approx(),
            dx.Approx(), dy.Approx(), InCircleBound128);
        if (sign != Unknown) return sign;
        return InCircleExact(ax.AsFraction(), ay.AsFraction(), bx.AsFraction(), by.AsFraction(),
            cx.AsFraction(), cy.AsFraction(), dx.AsFraction(), dy.AsFraction());
    }

    /// <summary>True when the closed segments p1-p2 and q1-q2 share at least one point (endpoints and
    /// collinear overlaps included). Exact.</summary>
    public static bool SegmentsIntersect(DRNumber64 p1x, DRNumber64 p1y, DRNumber64 p2x, DRNumber64 p2y,
        DRNumber64 q1x, DRNumber64 q1y, DRNumber64 q2x, DRNumber64 q2y)
    {
        int o1 = Orient2D(p1x, p1y, p2x, p2y, q1x, q1y);
        int o2 = Orient2D(p1x, p1y, p2x, p2y, q2x, q2y);
        int o3 = Orient2D(q1x, q1y, q2x, q2y, p1x, p1y);
        int o4 = Orient2D(q1x, q1y, q2x, q2y, p2x, p2y);
        if (o1 * o2 < 0 && o3 * o4 < 0) return true;
        return (o1 == 0 && InBox(p1x, p1y, p2x, p2y, q1x, q1y)) ||
               (o2 == 0 && InBox(p1x, p1y, p2x, p2y, q2x, q2y)) ||
               (o3 == 0 && InBox(q1x, q1y, q2x, q2y, p1x, p1y)) ||
               (o4 == 0 && InBox(q1x, q1y, q2x, q2y, p2x, p2y));
    }

    /// <summary>True when the closed segments p1-p2 and q1-q2 share at least one point. Exact.</summary>
    public static bool SegmentsIntersect(DRNumber128 p1x, DRNumber128 p1y, DRNumber128 p2x, DRNumber128 p2y,
        DRNumber128 q1x, DRNumber128 q1y, DRNumber128 q2x, DRNumber128 q2y)
    {
        int o1 = Orient2D(p1x, p1y, p2x, p2y, q1x, q1y);
        int o2 = Orient2D(p1x, p1y, p2x, p2y, q2x, q2y);
        int o3 = Orient2D(q1x, q1y, q2x, q2y, p1x, p1y);
        int o4 = Orient2D(q1x, q1y, q2x, q2y, p2x, p2y);
        if (o1 * o2 < 0 && o3 * o4 < 0) return true;
        return (o1 == 0 && InBox(p1x, p1y, p2x, p2y, q1x, q1y)) ||
               (o2 == 0 && InBox(p1x, p1y, p2x, p2y, q2x, q2y)) ||
               (o3 == 0 && InBox(q1x, q1y, q2x, q2y, p1x, p1y)) ||
               (o4 == 0 && InBox(q1x, q1y, q2x, q2y, p2x, p2y));
    }

    // For a point already known to be collinear with the segment: is it within the segment's bounding box?
    static bool InBox(DRNumber64 ax, DRNumber64 ay, DRNumber64 bx, DRNumber64 by, DRNumber64 x, DRNumber64 y) =>
        DRNumber64.Min(ax, bx) <= x && x <= DRNumber64.Max(ax, bx) &&
        DRNumber64.Min(ay, by) <= y && y <= DRNumber64.Max(ay, by);

    static bool InBox(DRNumber128 ax, DRNumber128 ay, DRNumber128 bx, DRNumber128 by, DRNumber128 x, DRNumber128 y) =>
        DRNumber128.Min(ax, bx) <= x && x <= DRNumber128.Max(ax, bx) &&
        DRNumber128.Min(ay, by) <= y && y <= DRNumber128.Max(ay, by);

    static int InCircleFilter(double ax, double ay, double bx, double by, double cx, double cy,
        double dx, double dy, double relative)
    {
        double adx = ax - dx, ady = ay - dy, bdx = bx - dx, bdy = by - dy, cdx = cx - dx, cdy = cy - dy;
        double alift = adx * adx + ady * ady, blift = bdx * bdx + bdy * bdy, clift = cdx * cdx + cdy * cdy;
        double det = alift * (bdx * cdy - cdx * bdy) + blift * (cdx * ady - adx * cdy) + clift * (adx * bdy - bdx * ady);
        // Magnitudes use |a|+|d| so that cancellation inside a difference does not hide input error.
        double ma = Math.Abs(ax) + Math.Abs(dx), na = Math.Abs(ay) + Math.Abs(dy);
        double mb = Math.Abs(bx) + Math.Abs(dx), nb = Math.Abs(by) + Math.Abs(dy);
        double mc = Math.Abs(cx) + Math.Abs(dx), nc = Math.Abs(cy) + Math.Abs(dy);
        double permanent = (mb * nc + mc * nb) * (ma * ma + na * na) +
                           (mc * na + ma * nc) * (mb * mb + nb * nb) +
                           (ma * nb + mb * na) * (mc * mc + nc * nc);
        if (permanent > 1e-250 && permanent < 1e250)
        {
            double bound = permanent * relative;
            if (det > bound) return 1;
            if (det < -bound) return -1;
        }
        return Unknown;
    }

    // All eight coordinates share one denominator, so the determinant is an integer polynomial.
    static int InCircleExact((BigInteger N, BigInteger D) ax, (BigInteger N, BigInteger D) ay,
        (BigInteger N, BigInteger D) bx, (BigInteger N, BigInteger D) by,
        (BigInteger N, BigInteger D) cx, (BigInteger N, BigInteger D) cy,
        (BigInteger N, BigInteger D) dx, (BigInteger N, BigInteger D) dy)
    {
        var all = new[] { ax, ay, bx, by, cx, cy, dx, dy };
        BigInteger common = BigInteger.One;
        foreach (var (_, d) in all) common = common / BigInteger.GreatestCommonDivisor(common, d) * d;
        var v = new BigInteger[8];
        for (int i = 0; i < 8; i++) v[i] = all[i].N * (common / all[i].D);
        BigInteger adx = v[0] - v[6], ady = v[1] - v[7], bdx = v[2] - v[6], bdy = v[3] - v[7],
                   cdx = v[4] - v[6], cdy = v[5] - v[7];
        BigInteger det = (adx * adx + ady * ady) * (bdx * cdy - cdx * bdy) +
                         (bdx * bdx + bdy * bdy) * (cdx * ady - adx * cdy) +
                         (cdx * cdx + cdy * cdy) * (adx * bdy - bdx * ady);
        return det.Sign;
    }

    const int Unknown = 2;

    // Stage 1: a double evaluation decides every case whose determinant is clearly away from zero.
    // NaN and infinities (coordinates outside the double range) fail the comparisons and fall through.
    static int Filter(double ax, double ay, double bx, double by, double cx, double cy, double relative)
    {
        double det = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
        double m = (Math.Abs(bx) + Math.Abs(ax)) * (Math.Abs(cy) + Math.Abs(ay)) +
                   (Math.Abs(by) + Math.Abs(ay)) * (Math.Abs(cx) + Math.Abs(ax));
        if (m > 1e-280 && m < 1e280)
        {
            double bound = m * relative;
            if (det > bound) return 1;
            if (det < -bound) return -1;
        }
        return Unknown;
    }

    struct Coord
    {
        public bool Negative;
        public UInt128 N;
        public ulong D;
        public int E;
    }

    static Coord Of(DRNumber64 x)
    {
        x.Parts(out bool negative, out ulong n, out ulong d, out int e);
        return new Coord { Negative = negative, N = n, D = d, E = e };
    }

    static Coord Of(DRNumber128 x)
    {
        x.Parts(out bool negative, out UInt128 n, out ulong d, out int e);
        return new Coord { Negative = negative, N = n, D = d, E = e };
    }

    static int BitLength(ulong value) => 64 - BitOperations.LeadingZeroCount(value);
    static int BitLength(UInt128 value) => 128 - (int)UInt128.LeadingZeroCount(value);

    // Stage 2: bring all six coordinates to one denominator and one binary scale per axis, then evaluate
    // the determinant with 128-bit integers. Gives up (false) when a scaled numerator needs more than 61 bits.
    static bool TryExactSign(Span<Coord> c, out int sign)
    {
        sign = 0;
        ulong common = 1;
        int xScale = int.MaxValue, yScale = int.MaxValue;
        for (int i = 0; i < 6; i++)
        {
            ref Coord k = ref c[i];
            if (k.N == 0) continue;
            int tn = (int)UInt128.TrailingZeroCount(k.N), td = BitOperations.TrailingZeroCount(k.D);
            k.N >>= tn;
            k.D >>= td;
            k.E += tn - td;
            if (k.D != 1 && common % k.D != 0)
            {
                ulong factor = k.D / FixedWidth.Gcd64(common, k.D);
                if (BitLength(common) + BitLength(factor) > 61) return false;
                common *= factor;
            }
            if ((i & 1) == 0) xScale = Math.Min(xScale, k.E); else yScale = Math.Min(yScale, k.E);
        }

        Span<long> v = stackalloc long[6];
        for (int i = 0; i < 6; i++)
        {
            ref Coord k = ref c[i];
            if (k.N == 0) continue;
            int shift = k.E - ((i & 1) == 0 ? xScale : yScale);
            ulong quotient = common / k.D;
            if (BitLength(k.N) + BitLength(quotient) + shift > 61) return false;
            long magnitude = (long)(((ulong)k.N * quotient) << shift);
            v[i] = k.Negative ? -magnitude : magnitude;
        }
        // |v| < 2^61, so every product is below 2^123 and the sum of three below 2^125.
        Int128 det = (Int128)v[2] * (v[5] - v[1]) + (Int128)v[0] * (v[3] - v[5]) + (Int128)v[4] * (v[1] - v[3]);
        sign = det > 0 ? 1 : det < 0 ? -1 : 0;
        return true;
    }

    // Stage 3: arbitrary precision, for operands that are far apart in scale or wide.
    static int Slow((BigInteger N, BigInteger D) ax, (BigInteger N, BigInteger D) ay,
                    (BigInteger N, BigInteger D) bx, (BigInteger N, BigInteger D) by,
                    (BigInteger N, BigInteger D) cx, (BigInteger N, BigInteger D) cy)
    {
        static (BigInteger N, BigInteger D) Sub((BigInteger N, BigInteger D) a, (BigInteger N, BigInteger D) b) =>
            (a.N * b.D - b.N * a.D, a.D * b.D);
        var l = Sub(bx, ax); var r = Sub(cy, ay);
        var s = Sub(by, ay); var t = Sub(cx, ax);
        return (l.N * r.N * (s.D * t.D) - s.N * t.N * (l.D * r.D)).Sign;
    }
}
