using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using DRNumber;

static class BetaFuzzChecks
{
    private delegate bool ExactFraction<T>(BigInteger n, BigInteger d, out T value);
    private delegate bool ReadBytes<T>(ReadOnlySpan<byte> bytes, out T value);

    public static void Run(int seed, int count)
    {
        if (count is < 1 or > 4096) throw new ArgumentOutOfRangeException(nameof(count));

        CheckWidth(new Layout(51, 1023, 28, 6), seed, count, bits => DRNumber64.FromBits((ulong)bits),
            value => value.Bits, value => value.AsFraction(), DRNumber64.FromFraction,
            DRNumber64.TryFromFractionExact, DRNumber64.Add, DRNumber64.Subtract,
            DRNumber64.Multiply, DRNumber64.Divide, DRNumber64.Remainder, DRNumber64.TryReadBytes);
        CheckWidth(new Layout(111, 16383, 58, 10), seed, count, DRNumber128.FromBits,
            value => value.Bits, value => value.AsFraction(), DRNumber128.FromFraction,
            DRNumber128.TryFromFractionExact, DRNumber128.Add, DRNumber128.Subtract,
            DRNumber128.Multiply, DRNumber128.Divide, DRNumber128.Remainder, DRNumber128.TryReadBytes);
        CheckMutableState(seed, count / 32);
    }

    private static void CheckWidth<T>(Layout layout, int seed, int count, Func<UInt128, T> fromBits,
        Func<T, UInt128> bits, Func<T, (BigInteger N, BigInteger D)> fraction,
        Func<BigInteger, BigInteger, Rounding, T> make, ExactFraction<T> exact,
        Func<T, T, Rounding, T> add, Func<T, T, Rounding, T> subtract,
        Func<T, T, Rounding, T> multiply, Func<T, T, Rounding, T> divide,
        Func<T, T, Rounding, T> remainder, ReadBytes<T> read) where T : struct, INumber<T>
    {
        var random = new Random(seed);
        var invariant = CultureInfo.InvariantCulture;
        var polish = CultureInfo.GetCultureInfo("pl-PL");
        bool baseline;
        AppContext.TryGetSwitch("DRNumber.BigIntegerOnly", out baseline);
        UInt128 fieldMask = (UInt128.One << layout.Field) - 1;
        Span<byte> tooShort = stackalloc byte[1];
        Span<char> shortChars = stackalloc char[1];
        byte[] malformed = new byte[17];
        int assertions = 0;
        string witness = "alias and signed minima";

        var alias = fromBits(layout.Mode | (UInt128)2 << layout.Field | 6);
        var third = make(1, 3, Rounding.BestFraction);
        Check(alias == third && bits(alias) != bits(third) && alias.GetHashCode() == third.GetHashCode());
        Check(!T.IsCanonical(alias) && T.IsCanonical(third));
        Check(bits(fromBits(layout.Sign)) == 0 && bits(fromBits(layout.Mode | layout.Sign | 1)) == 0);
        Check(fraction(T.CreateChecked(long.MinValue)) == ((BigInteger)long.MinValue, BigInteger.One));
        Check(fraction(T.CreateChecked(Int128.MinValue)) == ((BigInteger)Int128.MinValue, BigInteger.One));
        Expect<ArgumentException>(() => fromBits(layout.Mode | UInt128.One << layout.Field));
        Expect<JsonException>(() => JsonSerializer.Deserialize<T>("""{"Bits":1,"bits":2}"""));
        Expect<JsonException>(() => JsonSerializer.Deserialize<T>("""{"Bits":-1}"""));
        Expect<JsonException>(() => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize($"0x{layout.Mode:X}")));
        CheckFraction(JsonSerializer.Deserialize<T>("\"\\u0031/3\""), 1, 3);
        Expect<ArgumentException>(() => T.TryParse("12", NumberStyles.HexNumber, invariant, out _));

        for (int i = 0; i < count; i++)
        {
            UInt128 left = NextWord();
            UInt128 right = NextWord();
            // Bias some cases to nearby binary exponents and others to full-width rationals.
            if (i % 4 == 0)
            {
                left = layout.Mode | layout.Sign & left | left & (fieldMask << layout.Field) | (left & fieldMask) | 1;
                right = layout.Mode | layout.Sign & right | right & (fieldMask << layout.Field) | (right & fieldMask) | 1;
            }
            if (i % 16 == 1) left = (UInt128)(2 * layout.Bias + 1) << layout.Fraction;

            witness = $"case={i} left={left:X} right={right:X}";
            bool validLeft = TryDecode(left, out var a);
            bool validRight = TryDecode(right, out var b);
            if (validLeft)
            {
                var (n, d) = Reference(left);
                CheckFraction(a, n, d);
                Check(BigInteger.CreateChecked(a) == n / d);
                Check(bits(T.Parse(a.ToString("R", invariant), invariant)) == bits(a));
                var rawJson = JsonSerializer.Serialize(a);
                Check(bits(JsonSerializer.Deserialize<T>(rawJson)) == bits(a));
                Check(bits(JsonSerializer.Deserialize<T>(FormattableString.Invariant($$"""{"Bits":{{bits(a)}}}"""))) == bits(a));
                Check(!a.TryFormat(tooShort, out int bytesWritten, "R", invariant) && bytesWritten == 0);
                Check(!a.TryFormat(shortChars, out int charsWritten, "R", invariant) && charsWritten == 0);
            }

            if (validLeft && validRight)
            {
                var (an, ad) = Reference(left);
                var (bn, bd) = Reference(right);
                BigInteger crossLeft = an * bd;
                BigInteger crossRight = bn * ad;
                BigInteger denominator = ad * bd;
                Check(Math.Sign(a.CompareTo(b)) == crossLeft.CompareTo(crossRight));
                foreach (var policy in new[] { Rounding.BestFraction, Rounding.Binary })
                {
                    CheckOperation("add", crossLeft + crossRight, denominator, policy, add, a, b);
                    CheckOperation("subtract", crossLeft - crossRight, denominator, policy, subtract, a, b);
                    CheckOperation("multiply", an * bn, denominator, policy, multiply, a, b);
                    if (bn.IsZero)
                    {
                        Expect<DivideByZeroException>(() => divide(a, b, policy));
                        Expect<DivideByZeroException>(() => remainder(a, b, policy));
                    }
                    else
                    {
                        CheckOperation("divide", crossLeft, crossRight, policy, divide, a, b);
                        BigInteger q = crossLeft / crossRight;
                        CheckOperation("remainder", crossLeft - q * crossRight, denominator, policy, remainder, a, b);
                    }
                }
            }

            long numerator = random.NextInt64();
            long denominator64 = random.NextInt64(1, long.MaxValue);
            if (i % 2 == 0) numerator = -numerator;
            if (i % 8 == 0)
            {
                var best = make(numerator, denominator64, Rounding.BestFraction);
                Check(bits(best) == Oracle.Nearest(numerator, denominator64, layout));
                bool represented = fraction(best).N * denominator64 == numerator * fraction(best).D;
                Check(exact(numerator, denominator64, out var exactValue) == represented);
                if (represented) Check(bits(exactValue) == bits(best));
                else Check(exactValue == T.Zero);
                var binary = make(numerator, denominator64, Rounding.Binary);
                Check(bits(binary) == (represented ? bits(best) : Oracle.NearestBinary(numerator, denominator64, layout)));
            }
            else
            {
                int coefficient = random.Next(-900_000, 900_000);
                string jsonNumber = FormattableString.Invariant($"{coefficient}e-3");
                CheckFraction(JsonSerializer.Deserialize<T>(jsonNumber), coefficient, 1000);
                string localized = (coefficient / 1000m).ToString("F3", polish);
                Check(T.TryParse(Encoding.UTF8.GetBytes(localized), NumberStyles.Number, polish, out var value));
                CheckFraction(value, coefficient, 1000);
                Check(!T.TryParse(jsonNumber, NumberStyles.Integer, invariant, out _));
            }

            random.NextBytes(malformed);
            malformed[i % malformed.Length] = 0xff;
            Check(!T.TryParse(malformed, invariant, out var invalid) && invalid == T.Zero);
            Check(!T.TryParse(FormattableString.Invariant($"{numerator}/0/{denominator64}"), invariant, out _));
            Check(!T.TryParse("1e+-1", invariant, out _));
        }
        Console.WriteLine($"PASS fuzz width={typeof(T).Name} seed={seed} pairs={count} assertions={assertions} baseline={baseline}");

        UInt128 NextWord()
        {
            Span<byte> bytes = stackalloc byte[16];
            random.NextBytes(bytes);
            UInt128 word = 0;
            for (int j = 0; j < WireLength(layout); j++) word = (word << 8) | bytes[j];
            return word;
        }

        bool TryDecode(UInt128 word, out T value)
        {
            bool valid = (word & layout.Mode) != 0 ? (word & fieldMask) != 0
                : ((word & (layout.Sign - 1)) >> layout.Fraction) != (uint)(2 * layout.Bias + 1);
            Span<byte> payload = stackalloc byte[WireLength(layout)];
            UInt128 rest = word;
            for (int j = payload.Length - 1; j >= 0; j--)
            {
                payload[j] = (byte)rest;
                rest >>= 8;
            }
            Check(!read(payload[..(int)(word % (uint)payload.Length)], out var truncated) && truncated == T.Zero);
            Check(read(payload, out value) == valid);
            if (valid) Check(bits(value) == bits(fromBits(word)));
            else Expect<ArgumentException>(() => fromBits(word));
            return valid;
        }

        (BigInteger N, BigInteger D) Reference(UInt128 word)
        {
            bool negative = (word & layout.Sign) != 0;
            if ((word & layout.Mode) == 0)
            {
                var (n, d) = Oracle.BinaryValue(word & (layout.Sign - 1), layout);
                return (negative ? -n : n, d);
            }
            int modulus = 1 << layout.ExpBits;
            int scale = (int)(word >> (2 * layout.Field)) & (modulus - 1);
            if (scale >= modulus / 2) scale -= modulus;
            BigInteger numerator = (BigInteger)((word >> layout.Field) & fieldMask);
            return Oracle.Scale(negative ? -numerator : numerator, (BigInteger)(word & fieldMask), scale);
        }

        void CheckOperation(string operation, BigInteger n, BigInteger d, Rounding policy,
            Func<T, T, Rounding, T> compute, T left, T right)
        {
            var original = witness;
            witness = $"{original} {operation} {policy}";
            T expected;
            try { expected = make(n, d, policy); }
            catch (OverflowException)
            {
                Expect<OverflowException>(() => compute(left, right, policy));
                witness = original;
                return;
            }
            var actual = compute(left, right, policy);
            Check(bits(actual) == bits(expected), $"actual={bits(actual):X} expected={bits(expected):X}");
            witness = original;
        }

        void CheckFraction(T value, BigInteger n, BigInteger d)
        {
            var (actualN, actualD) = fraction(value);
            Check(actualD.Sign > 0 && actualN * d == n * actualD);
        }

        void Check(bool success, string? detail = null, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(success))] string? assertion = null)
        {
            assertions++;
            if (!success) throw new InvalidOperationException(
                $"Fuzz width={typeof(T).Name} seed={seed} baseline={baseline} {witness}: {assertion} {detail}");
        }

        void Expect<E>(Action action) where E : Exception
        {
            try { action(); }
            catch (E) { assertions++; return; }
            Check(false, $"expected {typeof(E).Name}");
        }
    }

    private static void CheckMutableState(int seed, int count)
    {
        var random = new Random(seed);
        var left = new ExactAccumulator();
        var right = new ExactAccumulator();
        for (int i = 0; i < count; i++)
        {
            left.Clear();
            right.Clear();
            var a = (N: (BigInteger)random.NextInt64(-100_000, 100_001), D: BigInteger.One << 350);
            var b = (N: (BigInteger)random.NextInt64(-100_000, 100_001),
                     D: (BigInteger.One << 240) + random.Next(1, 10_000));
            left.AddFraction(a.N, a.D);
            right.AddFraction(b.N, b.D);
            left.Merge(right);
            right.Clear();
            right.AddFraction(-121, 71);
            left.Merge(left);
            var (n, d) = left.ToFraction();
            if (n * a.D * b.D != 2 * (a.N * b.D + b.N * a.D) * d || right.ToFraction() != (-121, 71))
                throw new InvalidOperationException($"Aliased merge state seed={seed} case={i} inputs={a},{b}");
        }
        Console.WriteLine($"PASS accumulator merge/reset seed={seed} rounds={count}");
    }

    private static int WireLength(Layout layout) => layout.Fraction == 51 ? 8 : 16;

    public static void Stress(string scenario)
    {
        long initial = GC.GetTotalAllocatedBytes(precise: true);
        var timer = Stopwatch.StartNew();
        switch (scenario)
        {
            case "text":
                string coefficient = "1" + new string('0', 4094) + "1";
                string decimalInput = coefficient + "e-4095";
                var parsed = DRNumber128.Parse(Encoding.UTF8.GetBytes(decimalInput));
                Require(parsed == DRNumber128.One);
                Require(!DRNumber128.TryParse("1e" + new string('9', 4096), out _));
                Require(!DRNumber64.TryParse(Encoding.UTF8.GetBytes(coefficient + "/0"), out _));
                var tiny = DRNumber128.FromBits(1);
                string expanded = tiny.ToString("G", CultureInfo.InvariantCulture);
                Require(expanded.Length > 4900 && DRNumber128.Parse(expanded).Bits == tiny.Bits);
                break;
            case "growth":
                var accumulator = new ExactAccumulator();
                BigInteger n = 0, d = 1;
                for (int k = 1; k <= 128; k++)
                {
                    BigInteger denominator = (BigInteger.One << (32 + k)) - 1;
                    accumulator.AddFraction(1, denominator);
                    n = n * denominator + d;
                    d *= denominator;
                }
                var (actualN, actualD) = accumulator.ToFraction();
                Require(actualN * d == n * actualD && actualD.GetBitLength() > 4096);
                accumulator.Merge(accumulator);
                var (doubledN, doubledD) = accumulator.ToFraction();
                Require(doubledN * actualD == 2 * actualN * doubledD);
                accumulator.Clear();
                accumulator.AddFraction(-3, 7);
                Require(accumulator.ToFraction() == (-3, 7));
                var moments = new ExactMoments();
                var input = DRNumber64.FromFraction(7, 9);
                moments.AddRange([input], [input]);
                var frozen = moments.Snapshot();
                var recipient = new ExactMoments();
                recipient.Merge(moments);
                moments.Clear();
                moments.AddRange([-input], [input]);
                recipient.Merge(recipient);
                Require(frozen.ToStatistics64().MeanX == input && recipient.Snapshot().ToStatistics64().MeanX == input);
                break;
            case "quotient":
                var large = DRNumber128.FromBigInteger(BigInteger.One << 16000);
                var divisor = DRNumber128.FromFraction(37, 19);
                BigInteger exactRemainder = (BigInteger.One << 16000) * 19 % 37;
                Require(DRNumber128.Remainder(large, divisor, Rounding.BestFraction).AsFraction() ==
                    DRNumber128.FromFraction(exactRemainder, 19).AsFraction());
                break;
            default:
                throw new ArgumentException("Unknown stress scenario.", nameof(scenario));
        }
        using var process = Process.GetCurrentProcess();
        Console.WriteLine($"PASS stress scenario={scenario} ms={timer.Elapsed.TotalMilliseconds:F3} " +
            $"allocated={GC.GetTotalAllocatedBytes(precise: true) - initial} peakRss={process.PeakWorkingSet64}");

        static void Require(bool expected, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(expected))] string? assertion = null)
        {
            if (!expected) throw new InvalidOperationException($"Resource stress mismatch: {assertion}");
        }
    }
}
