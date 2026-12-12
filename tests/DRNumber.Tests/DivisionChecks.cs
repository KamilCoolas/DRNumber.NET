using System.Buffers.Binary;
using System.Numerics;
using DRNumber;

static class DivisionChecks
{
    internal static void Run(bool extended, bool trace = false)
    {
        CheckWidth(new Layout(51, 1023, 28, 6), DRNumber64.Divide, DRNumber64.TryDivideExact,
            bits => DRNumber64.FromBits((ulong)bits), x => x.Bits, extended, trace);
        CheckWidth(new Layout(111, 16383, 58, 10), DRNumber128.Divide, DRNumber128.TryDivideExact,
            DRNumber128.FromBits, x => x.Bits, extended, trace);
    }

    private delegate bool ExactDivide<T>(T a, T b, out T result);

    private static void CheckWidth<T>(Layout layout, Func<T, T, Rounding, T> divide,
        ExactDivide<T> tryExact, Func<UInt128, T> make, Func<T, UInt128> bits, bool extended, bool trace)
    {
        int f = layout.Fraction, bias = layout.Bias;
        UInt128 unit = UInt128.One << f;
        UInt128 max = layout.MaxBinary;
        var samples = new List<(string Name, UInt128 X, UInt128 Y)>();
        var random = new Random(0xD1020 + f);

        UInt128 Normal(int top, UInt128 fraction = default) => ((UInt128)(top + bias) << f) | fraction;
        void Add(string name, UInt128 x, UInt128 y) => samples.Add((name, x, y));

        Add("zero", 0, Normal(0));
        Add("zero-divisor", Normal(0), 0);
        Add("zero-over-zero", 0, 0);
        Add("exact-dyadic", Normal(0), Normal(-1));
        Add("exact-reduced-dyadic", Normal(0, unit >> 1), Normal(1, unit >> 1));
        Add("exact-rational-alias", Normal(0), Normal(2, 3 * (unit >> 2)));
        Add("exact-admission-denominator-bound", Normal(layout.MinRational - 1),
            Normal(layout.Field - 1, unit - (UInt128.One << (f - layout.Field + 1))));
        Add("exact-rational-gcd", Normal(0, unit >> 1), Normal(2, unit >> 2));
        Add("inexact-registered", Normal(0), Normal(f - 2, unit - 4));
        Add("mixed", Normal(-1), layout.Mode | (UInt128.One << layout.Field) | 3);
        Add("rational", layout.Mode | (UInt128.One << layout.Field) | 5,
            layout.Mode | (UInt128.One << layout.Field) | 7);
        Add("half-min-subnormal-even", 1, Normal(1));
        Add("subnormal-odd-midpoint", 3, Normal(1));
        Add("subnormal-even-midpoint", 5, Normal(1));
        Add("negative-half-min-subnormal", 1 | layout.Sign, Normal(1));
        Add("above-half-min-subnormal", 1, Normal(0, unit - 1));
        Add("below-half-min-subnormal", 1, Normal(1, 1));
        Add("subnormal-to-normal-midpoint", Normal(2 - bias, unit - 1), Normal(2));
        Add("normal-to-subnormal", unit, Normal(0, 1));
        Add("largest-subnormal", unit - 1, Normal(0));
        Add("deep-underflow", 1, max);
        Add("overflow", max, Normal(-1));
        Add("near-overflow", max, Normal(0, 1));
        Add("overflow-adjacent", max, Normal(-1, unit - 1));
        Add("wide-exponent", Normal(610, 7654321), Normal(-137, 123457));
        if (f == 51)
        {
            Add("single-rounding-witness", 0xA96907D731BF8, 0x1FFACC2FB445EB9F);
            Add("second-rational-exponent-witness", 0x20BB7B4004DA6DE7, 0x1FFD353D27514FE5);
        }


        foreach (int top in new[] { layout.MinRational - layout.Field, layout.MinRational - 2,
                     layout.MinRational - 1, layout.MinRational, layout.MinRational + 1,
                     -1, 0, 1, layout.MaxRational - 1, layout.MaxRational, layout.MaxRational + 1,
                     layout.MaxRational + layout.Field })
        {
            Add("rational-window", Normal(top, unit - 5), Normal(0, 13));
            Add("rational-window-scale", Normal(top, 3), Normal(0, unit - 9) | layout.Sign);
        }

        for (int i = 0; i < (extended ? 720 : 32); i++)
        {
            UInt128 left = Fraction(), right = Fraction();
            var sign = (i & 1) != 0 ? layout.Sign : 0;
            if (i % 3 == 0)
                Add("random-full-exponents", Normal(random.Next(1 - bias, bias + 1), left) | sign,
                    Normal(random.Next(1 - bias, bias + 1), right));
            else if (i % 3 == 1)
                Add("random-subnormal-neighborhood", Normal(1 - bias + i % 2, left) | sign,
                    Normal(random.Next(0, f + 2), right));
            else
                Add("random-rational-neighborhood",
                    Normal(random.Next(layout.MinRational - layout.Field, layout.MaxRational + layout.Field + 1), left),
                    Normal(0, right) | sign);
        }

        foreach (var (name, xWord, yWord) in samples)
        {
            var x = make(xWord);
            var y = make(yWord);
            var (a, b) = Decode(xWord, layout);
            var (c, d) = Decode(yWord, layout);
            BigInteger n = a * d, denominator = b * c;
            if (denominator.Sign < 0)
                (n, denominator) = (-n, -denominator);
            var limit = (BigInteger.One << (bias + 1)) - (BigInteger.One << (bias - f - 1));
            bool overflow = !denominator.IsZero && BigInteger.Abs(n) >= limit * denominator;

            UInt128 best = n.IsZero || denominator.IsZero || overflow ? 0 : Oracle.Nearest(n, denominator, layout);
            var (bestN, bestD) = Decode(best, layout);
            bool exact = !denominator.IsZero && !overflow && bestN * denominator == n * bestD;
            foreach (var policy in Enum.GetValues<Rounding>())
            {
                if (trace)
                {
                    Console.Error.WriteLine($"CASE {(f == 51 ? 64 : 128)},{policy},{name},{xWord:X},{yWord:X}");
                    AppContext.SetSwitch("DRNumber.ResearchTrace", true);
                }

                UInt128 actual = 0;
                Type? exception = null;
                try { actual = bits(divide(x, y, policy)); }
                catch (Exception e) { exception = e.GetType(); }
                finally
                {
                    if (trace)
                        AppContext.SetSwitch("DRNumber.ResearchTrace", false);
                }

                if (denominator.IsZero || overflow)
                {
                    Require(exception == (overflow ? typeof(OverflowException) : typeof(DivideByZeroException)),
                        name, xWord, yWord, $"exception for {policy}");
                    continue;
                }

                var expected = policy == Rounding.BestFraction || exact ? best : Oracle.NearestBinary(n, denominator, layout);
                Require(exception is null && actual == expected, name, xWord, yWord,
                    $"{policy} expected {expected:X}, observed {actual:X} ({exception})");
            }

            if (denominator.IsZero)
            {
                try { _ = tryExact(x, y, out _); }
                catch (DivideByZeroException) { continue; }
                Require(false, name, xWord, yWord, "exact division by zero");
            }
            else
            {
                bool success = tryExact(x, y, out var value);
                Require(success == exact && bits(value) == (exact ? best : 0), name, xWord, yWord, "exact status and word");
            }
        }

        Console.WriteLine($"PASS {typeof(T).Name} independent division: {samples.Count} operand pairs, both policies and exact status");
        return;

        UInt128 Fraction()
        {
            Span<byte> data = stackalloc byte[16];
            random.NextBytes(data);
            return BinaryPrimitives.ReadUInt128LittleEndian(data) & (unit - 1);
        }
    }

    internal static (BigInteger N, BigInteger D) Decode(UInt128 word, Layout layout)
    {
        UInt128 magnitude = word & ~layout.Sign;
        var (n, d) = (magnitude & layout.Mode) == 0
            ? Oracle.BinaryValue(magnitude, layout)
            : CertifiedTieChecks.Decode(magnitude, layout);
        return ((word & layout.Sign) != 0 ? -n : n, d);
    }

    private static void Require(bool good, string name, UInt128 x, UInt128 y, string detail)
    {
        if (!good)
            throw new InvalidOperationException($"Division {name}, {x:X}/{y:X}: {detail}");
    }
}
