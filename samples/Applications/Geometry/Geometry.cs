using System.Numerics;

namespace DRNumber.Examples;

internal static class Geometry
{
    internal static void Run()
    {
        // Deterministic near-collinear survey-style coordinates.
        Fraction offset = new(1L << 40, 1);
        Fraction[] source = [offset, offset, offset + 1, offset + 1, offset + 2, offset + 2 + new Fraction(1, 100000)];
        var d = source.Select(value => value.ToDouble()).ToArray();
        var a = source.Select(value => value.To64()).ToArray();
        var b = source.Select(value => value.To128()).ToArray();
        int expected = Orient(source);
        int binaryStored = Orient(d.Select(Fraction.FromDouble).ToArray());
        int narrowStored = Orient(a.Select(Example.Decode).ToArray());
        int wideStored = Orient(b.Select(Example.Decode).ToArray());
        Example.Require(expected == 1 && binaryStored == 0 && wideStored == 1, "Near-collinear source witness.");
        Console.WriteLine($"Orient2D source={expected}; stored signs Double={binaryStored}, DR64={narrowStored}, DR128={wideStored}");
        Example.Measure("Double direct sign", () => Math.Sign((d[2] - d[0]) * (d[5] - d[1]) -
            (d[3] - d[1]) * (d[4] - d[0])), x => x, expected);
        Example.Require(FilteredOrient(d) == binaryStored, "Filtered sign over stored coordinates.");
        Example.Measure("Filtered binary64 sign", () => FilteredOrient(d), x => x, expected);
        Example.Measure("DR64 stored sign", () => Predicates.Orient2D(a[0], a[1], a[2], a[3], a[4], a[5]), x => x, expected);
        Example.Measure("DR128 stored sign", () => Predicates.Orient2D(b[0], b[1], b[2], b[3], b[4], b[5]), x => x, expected);

        Fraction[] circle = [0, 0, 1, 0, 0, 1, 1, 1 - new Fraction(1, BigInteger.One << 60)];
        var circle64 = circle.Select(value => value.To64()).ToArray();
        var circle128 = circle.Select(value => value.To128()).ToArray();
        int exactCircle = InCircle(circle);
        var circleDouble = circle.Select(value => value.ToDouble()).ToArray();
        int storedCircle = InCircle(circleDouble.Select(Fraction.FromDouble).ToArray());
        Example.Require(FilteredInCircle(circleDouble) == storedCircle &&
            exactCircle == 1 && storedCircle == 0, "Near-cocircular source and binary64 stored inputs.");
        Example.Measure("Double near-circle", () => Math.Sign(CircleDeterminant(circleDouble, out _)), x => x, exactCircle);
        Example.Measure("Filtered binary64 circle", () => FilteredInCircle(circleDouble), x => x, exactCircle);
        Example.Measure("DR64 near-circle", () => Predicates.InCircle(circle64[0], circle64[1], circle64[2],
            circle64[3], circle64[4], circle64[5], circle64[6], circle64[7]), x => x, exactCircle);
        Example.Measure("DR128 near-circle", () => Predicates.InCircle(circle128[0], circle128[1], circle128[2],
            circle128[3], circle128[4], circle128[5], circle128[6], circle128[7]), x => x, exactCircle);

        Fraction[] points = [0, 0, 2, 2, 0, 2, 2, 0];
        var segment64 = points.Select(p => p.To64()).ToArray();
        var segment128 = points.Select(p => p.To128()).ToArray();
        bool crossing = ProperCrossing(points, (a, b, c, d, e, f) => Orient([a, b, c, d, e, f]));
        Example.Require(crossing, "Proper segment intersection.");
        Example.Measure("DR64 proper crossing", () => ProperCrossing(segment64, Predicates.Orient2D),
            value => value ? 1 : 0, 1);
        Example.Measure("DR128 proper crossing", () => ProperCrossing(segment128, Predicates.Orient2D),
            value => value ? 1 : 0, 1);
    }

    private static bool ProperCrossing<T>(T[] p, Func<T, T, T, T, T, T, int> orient)
    {
        return orient(p[0], p[1], p[2], p[3], p[4], p[5]) * orient(p[0], p[1], p[2], p[3], p[6], p[7]) < 0 &&
            orient(p[4], p[5], p[6], p[7], p[0], p[1]) * orient(p[4], p[5], p[6], p[7], p[2], p[3]) < 0;
    }

    // A conservative first-stage orient2d bound for the normal, finite differences in this fixture.
    // The fallback operates exactly on the binary64 coordinates.
    private static int FilteredOrient(double[] p)
    {
        double left = (p[0] - p[4]) * (p[3] - p[5]);
        double right = (p[1] - p[5]) * (p[2] - p[4]);
        double determinant = left - right;
        double bound = 3.34e-16 * (Math.Abs(left) + Math.Abs(right));
        return Math.Abs(determinant) > bound ? Math.Sign(determinant) : Orient(p.Select(Fraction.FromDouble).ToArray());
    }

    private static int FilteredInCircle(double[] p)
    {
        double determinant = CircleDeterminant(p, out double permanent);
        return Math.Abs(determinant) > 1.12e-15 * permanent
            ? Math.Sign(determinant) : InCircle(p.Select(Fraction.FromDouble).ToArray());
    }

    private static double CircleDeterminant(double[] p, out double permanent)
    {
        double ax = p[0] - p[6], ay = p[1] - p[7], bx = p[2] - p[6], by = p[3] - p[7];
        double cx = p[4] - p[6], cy = p[5] - p[7];
        double a = ax * ax + ay * ay, b = bx * bx + by * by, c = cx * cx + cy * cy;
        double bxc = bx * cy, cxb = cx * by, cxa = cx * ay, axc = ax * cy, axb = ax * by, bxa = bx * ay;
        permanent = (Math.Abs(bxc) + Math.Abs(cxb)) * a + (Math.Abs(cxa) + Math.Abs(axc)) * b +
            (Math.Abs(axb) + Math.Abs(bxa)) * c;
        return a * (bxc - cxb) + b * (cxa - axc) + c * (axb - bxa);
    }

    private static int Orient(Fraction[] p) =>
        ((p[2] - p[0]) * (p[5] - p[1]) - (p[3] - p[1]) * (p[4] - p[0])).N.Sign;

    private static int InCircle(Fraction[] p)
    {
        Fraction ax = p[0] - p[6], ay = p[1] - p[7], bx = p[2] - p[6], by = p[3] - p[7];
        Fraction cx = p[4] - p[6], cy = p[5] - p[7];
        return ((ax * ax + ay * ay) * (bx * cy - by * cx) +
                (bx * bx + by * by) * (cx * ay - cy * ax) +
                (cx * cx + cy * cy) * (ax * by - ay * bx)).N.Sign;
    }
}
