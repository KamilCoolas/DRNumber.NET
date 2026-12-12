using System.Numerics;
using DRNumber;

static class RationalArithmeticChecks
{
    private delegate bool Exact<T>(T x, T y, out T result);

    internal static void Run(bool extended, bool trace)
    {
        CheckWidth(new Layout(51, 1023, 28, 6), word => DRNumber64.FromBits((ulong)word), x => x.Bits,
            [DRNumber64.Add, DRNumber64.Subtract, DRNumber64.Multiply, DRNumber64.Divide],
            [DRNumber64.TryAddExact, DRNumber64.TrySubtractExact, DRNumber64.TryMultiplyExact, DRNumber64.TryDivideExact]);
        CheckWidth(new Layout(111, 16383, 58, 10), DRNumber128.FromBits, x => x.Bits,
            [DRNumber128.Add, DRNumber128.Subtract, DRNumber128.Multiply, DRNumber128.Divide],
            [DRNumber128.TryAddExact, DRNumber128.TrySubtractExact, DRNumber128.TryMultiplyExact, DRNumber128.TryDivideExact]);

        void CheckWidth<T>(Layout layout, Func<UInt128, T> make, Func<T, UInt128> bits,
            Func<T, T, Rounding, T>[] round, Exact<T>[] exact)
        {
            ulong limit = (1UL << layout.Field) - 1;
            var samples = new List<(string Name, UInt128 X, UInt128 Y)>();
            var random = new Random(0x3010 + layout.Field);
            UInt128 Bin(int exponent, UInt128 fraction = default) =>
                ((UInt128)(exponent + layout.Bias) << layout.Fraction) | fraction;
            UInt128 Rat(ulong n, ulong d, int e) => layout.Mode |
                ((UInt128)(e & ((1 << layout.ExpBits) - 1)) << (2 * layout.Field)) |
                ((UInt128)n << layout.Field) | d;

            var shared = Rat(11, 17, -3);
            var third = Rat(1, 3, 0);
            samples.Add(("raw-common", shared, Rat(5, 17, -3)));
            samples.Add(("raw-common-signed", shared, Rat(7, 17, -3) | layout.Sign));
            samples.Add(("raw-common-cancel", shared, shared));
            samples.Add(("raw-common-high-scale", Rat(11, 17, layout.MaxRational - 7),
                Rat(13, 17, layout.MaxRational - 7)));
            samples.Add(("carry", Rat(limit, limit - 2, 0), Rat(limit - 2, limit - 2, 0)));
            samples.Add(("carry-inexact", Rat(limit, limit - 2, 0), Rat(limit - 1, limit - 2, 0)));
            samples.Add(("carry-inexact-high", Rat(limit, limit - 2, layout.MaxRational),
                Rat(limit - 1, limit - 2, layout.MaxRational)));
            samples.Add(("raw-common-dyadic", Rat(7, 17, 0), Rat(10, 17, 0)));
            samples.Add(("reduced-common", Rat(12, 21, -2), Rat(10, 35, -1)));
            samples.Add(("normalized-scale", Rat(4, 17, -2), Rat(3, 17, 0)));
            samples.Add(("different-denominators", third, Rat(1, 7, 0)));
            samples.Add(("cross-cancel", Rat(limit - 2, 5, -1), Rat(7, limit - 2, 0)));
            samples.Add(("nonreduced-cross-cancel", Rat(27, 45, -1), Rat(30, 63, 1)));
            samples.Add(("wide-scale", shared, Rat(limit, 17, layout.MaxRational)));
            samples.Add(("scale-boundary", Rat(1, limit, layout.MinRational), Rat(1, limit, layout.MinRational + 1)));
            foreach (int gap in new[] { 1, 3, 7, 8, 9, 63, 64, 127, 128, 129 })
            {
                if (gap > layout.MaxRational - layout.MinRational)
                    continue;
                UInt128 lower = Rat(11, limit, layout.MinRational), upper = Rat(limit, limit, layout.MinRational + gap);
                samples.Add(($"scale-{gap}", lower, upper));
                samples.Add(($"scale-reverse-{gap}", upper, lower | layout.Sign));
            }
            if (layout.MaxRational >= 63)
                samples.Add(("shift-wrap-exact", Rat(1, 1, 0), Rat(2, 1, 63)));
            samples.Add(("mixed-dyadic", Bin(-1), Rat(3, 4, 0)));
            samples.Add(("mixed-wide-significand", Bin(0, 3), third));
            samples.Add(("mixed-cancel", Bin(0), Rat(2, 8, 2)));
            samples.Add(("mixed-half-third", Bin(-1), third));
            samples.Add(("mixed-reverse", third | layout.Sign, Bin(-1)));
            samples.Add(("min-subnormal", 1, third));
            samples.Add(("subnormal-half-tie", 1 | layout.Sign, Rat(3, 6, 0)));
            samples.Add(("overflow", layout.MaxBinary, Rat(2, 1, 0)));
            samples.Add(("near-overflow", layout.MaxBinary, Rat(limit, limit - 2, 0)));
            samples.Add(("negative-zero-alias", layout.Sign, third));
            samples.Add(("rational-zero-divisor", third, layout.Mode | layout.Sign | 3));
            samples.Add(("zero-divisor", third, 0));
            samples.Add(("zero-dividend", 0, third));

            for (int i = 0; i < (extended ? 160 : 12); i++)
            {
                ulong a = (ulong)random.NextInt64(1, (long)limit + 1);
                ulong b = (ulong)random.NextInt64(1, (long)limit + 1);
                ulong c = (ulong)random.NextInt64(1, (long)limit + 1);
                ulong d = (ulong)random.NextInt64(1, (long)limit + 1);
                int exponent = random.Next(layout.MinRational, layout.MaxRational - 3);
                UInt128 left = Rat(a, b, exponent) | ((i & 1) == 0 ? layout.Sign : 0);
                UInt128 right = (i % 4) switch
                {
                    0 => Rat(c, b, exponent),
                    1 => Rat(c, b, exponent + 3),
                    2 => Rat(c, d, exponent),
                    _ => Bin(exponent, c) | layout.Sign
                };
                samples.Add(("random", left, right));
            }

            var overflowThreshold = (BigInteger.One << (layout.Bias + 1)) -
                (BigInteger.One << (layout.Bias - layout.Fraction - 1));
            string[] operations = ["Add", "Subtract", "Multiply", "Divide"];
            foreach (var (name, xWord, yWord) in samples)
            {
                T x = make(xWord), y = make(yWord);
                var (a, b) = DivisionChecks.Decode(xWord, layout);
                var (c, d) = DivisionChecks.Decode(yWord, layout);
                for (int op = 0; op < operations.Length; op++)
                {
                    var (n, denominator) = op switch
                    {
                        0 => (a * d + c * b, b * d),
                        1 => (a * d - c * b, b * d),
                        2 => (a * c, b * d),
                        _ => (a * d, b * c)
                    };
                    if (denominator.Sign < 0)
                        (n, denominator) = (-n, -denominator);

                    bool zeroDivisor = denominator.IsZero;
                    bool overflow = !zeroDivisor && BigInteger.Abs(n) >= overflowThreshold * denominator;
                    UInt128 best = n.IsZero || zeroDivisor || overflow ? 0 : Oracle.Nearest(n, denominator, layout);
                    var (bestN, bestD) = DivisionChecks.Decode(best, layout);
                    bool representable = !zeroDivisor && !overflow && bestN * denominator == n * bestD;
                    foreach (var policy in Enum.GetValues<Rounding>())
                    {
                        if (trace)
                        {
                            Console.Error.WriteLine($"CASE {typeof(T).Name},{policy},{operations[op]},{name},{xWord:X},{yWord:X}");
                            AppContext.SetSwitch("DRNumber.ResearchTrace", true);
                        }

                        UInt128 actual = 0;
                        Type? error = null;
                        try { actual = bits(round[op](x, y, policy)); }
                        catch (Exception e) { error = e.GetType(); }
                        finally { if (trace) AppContext.SetSwitch("DRNumber.ResearchTrace", false); }
                        Type? expectedError = zeroDivisor ? typeof(DivideByZeroException) : overflow ? typeof(OverflowException) : null;
                        Require(error == expectedError, $"{policy} status {error}, expected {expectedError}");
                        if (expectedError is null)
                        {
                            UInt128 expected = policy == Rounding.BestFraction || representable
                                ? best : Oracle.NearestBinary(n, denominator, layout);
                            Require(actual == expected, $"{policy} word {actual:X}, expected {expected:X}");
                        }
                    }

                    bool success = false;
                    T value = default!;
                    Type? exactError = null;
                    try { success = exact[op](x, y, out value); }
                    catch (Exception e) { exactError = e.GetType(); }
                    Require(exactError == (zeroDivisor ? typeof(DivideByZeroException) : null),
                        $"exact status {exactError}");
                    if (!zeroDivisor)
                        Require(success == representable && bits(value) == (representable ? best : 0),
                            $"exact status/word {success}/{bits(value):X}, expected {representable}/{(representable ? best : 0):X}");

                    void Require(bool good, string detail)
                    {
                        if (!good)
                            throw new InvalidOperationException($"{name} {operations[op]} ({xWord:X}, {yWord:X}): {detail}");
                    }
                }
            }

            Console.WriteLine($"PASS {typeof(T).Name} independent rational/mixed arithmetic: {samples.Count * 4} operations, both policies and exact status");
        }
    }
}
