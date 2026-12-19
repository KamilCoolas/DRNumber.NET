using System.Numerics;
using DRNumber;

internal static class ResourceControlChecks
{
    internal static void Run()
    {
        var limits = new DRNumberParseLimits(4096, 1024, 1024, 1024, 5000, 30000, 1_000_000_000);
        var small = new DRNumberParseLimits(32, 4, 4, 4, 3, 32, 2048);
        var cancelled = new CancellationToken(true);
        foreach (var rounding in Enum.GetValues<Rounding>())
        {
            foreach (var (text, n, d) in new (string, long, long)[]
                     { ("1/7", 1, 7), ("-1.25e2", -125, 1), ("+0.001", 1, 1000), ("12/-27", 12, -27) })
            {
                Require(DRNumber64.TryParseBounded(text, limits, rounding, out var a) == DRNumberOperationStatus.Success &&
                    a == DRNumber64.FromFraction(n, d, rounding));
                Require(DRNumber128.TryParseBounded(System.Text.Encoding.UTF8.GetBytes(text), limits, rounding, out var b) ==
                    DRNumberOperationStatus.Success && b == DRNumber128.FromFraction(n, d, rounding));
                Require(DRNumber64.TryParseBounded(a.ToString("R"), limits, rounding, out var raw) ==
                    DRNumberOperationStatus.Success && raw.Bits == a.Bits);
            }
            Require(DRNumber64.TryParseBounded(new string('1', 100_000), small, rounding, out var failure) ==
                DRNumberOperationStatus.InputLimitExceeded && failure == DRNumber64.Zero);
            Require(DRNumber64.TryParseBounded(new string(' ', 33) + "1", small, rounding, out _) == DRNumberOperationStatus.InputLimitExceeded);
            Require(DRNumber128.TryParseBounded("0e9999999999999999999999", small, rounding, out _) == DRNumberOperationStatus.BudgetExceeded);
            Require(DRNumber128.TryParseBounded("0e4", small, rounding, out _) == DRNumberOperationStatus.BudgetExceeded);
            Require(DRNumber128.TryParseBounded("12345/1", small, rounding, out _) == DRNumberOperationStatus.InputLimitExceeded);
            Require(DRNumber128.TryParseBounded("1/12345", small, rounding, out _) == DRNumberOperationStatus.InputLimitExceeded);
            Require(DRNumber128.TryParseBounded("12345", small, rounding, out _) == DRNumberOperationStatus.InputLimitExceeded);
            Require(DRNumber64.TryParseBounded("1/0", limits, rounding, out _) == DRNumberOperationStatus.InvalidInput);
            Require(DRNumber64.TryParseBounded("1\u0000", limits, rounding, out _) == DRNumberOperationStatus.InvalidInput);
            Require(DRNumber64.TryParseBounded("1,2", limits, rounding, out _) == DRNumberOperationStatus.InvalidInput);
            Require(DRNumber128.TryParseBounded(new byte[] { 0xc0, 0x80 }, limits, rounding, out _) == DRNumberOperationStatus.InvalidInput);
            Require(DRNumber64.TryParseBounded("1e400", limits, rounding, out _) == DRNumberOperationStatus.OutOfRange);
            Require(DRNumber128.TryParseBounded("1"u8, small, rounding, out _, cancelled) == DRNumberOperationStatus.Cancelled);
            Require(DRNumber64.TryParseBounded("1", new(1, 1, 1, 1, 0, 5, 25), rounding, out _) == DRNumberOperationStatus.BudgetExceeded);
        }

        var resource = new ExactResourceLimits(3, 64, 64, 128, 128);
        var controlled = new ControlledExactAccumulator(resource);
        DRNumber64[] values = [DRNumber64.FromFraction(1, 7), DRNumber64.FromFraction(-1, 3), DRNumber64.One, DRNumber64.One];
        var batch = controlled.TryAddRange(values);
        Require(batch == new ExactBatchResult(DRNumberOperationStatus.BudgetExceeded, 3));
        Require(controlled.Count == 3 && controlled.ToFraction() == (new BigInteger(17), new BigInteger(21)));
        Require(controlled.TryToDRNumber64(Rounding.Binary, out var encoded) == DRNumberOperationStatus.Success && encoded == DRNumber64.FromFraction(17, 21));
        Require(controlled.TryToDRNumber128(Rounding.Binary, out _, cancelled) == DRNumberOperationStatus.Cancelled);
        Require(controlled.TryMerge(controlled) == DRNumberOperationStatus.BudgetExceeded);
        Require(controlled.TryAdd(DRNumber64.One, cancelled) == DRNumberOperationStatus.Cancelled && controlled.Count == 3);
        controlled.Clear();
        Require(controlled.TryAddProducts(values.AsSpan(0, 2), values.AsSpan(0, 2)).Processed == 2);
        Require(controlled.ToFraction() == (new BigInteger(58), new BigInteger(441)));

        var moments = new ControlledExactMoments(new(3, 12, 12, 32, 256));
        Require(moments.TryAdd(DRNumber64.One, DRNumber64.One) == DRNumberOperationStatus.Success);
        var before = moments.Snapshot();
        Require(moments.TryAdd(DRNumber64.FromInt64(128), DRNumber64.One) == DRNumberOperationStatus.BudgetExceeded);
        Require(moments.Count == 1 && moments.Snapshot().SumXX == before.SumXX && moments.Snapshot().SumX == before.SumX);
        Require(moments.TryAdd(DRNumber128.One, DRNumber128.One, cancelled) == DRNumberOperationStatus.Cancelled);
        Require(moments.TryMerge(moments) == DRNumberOperationStatus.Success && moments.Count == 2);
        Require(before.Count == 1 && before.SumXY == (BigInteger.One, BigInteger.One));
        moments.Clear();
        Require(moments.Count == 0 && moments.TryAdd(DRNumber128.One, DRNumber128.One) == DRNumberOperationStatus.Success);

        DRNumber128[] wide = Enumerable.Range(1, 160).Select(i => DRNumber128.FromFraction(i % 7 - 3, i % 13 + 1)).ToArray();
        var generous = new ExactResourceLimits(1000, 10000, 10000, 20000, 100000);
        var serial = new ControlledExactMoments(generous);
        Require(serial.TryAddRange(wide, wide).Status == DRNumberOperationStatus.Success);
        var chunks = new ControlledExactMoments[4];
        Parallel.For(0, chunks.Length, i =>
        {
            chunks[i] = new ControlledExactMoments(generous);
            Require(chunks[i].TryAddRange(wide.AsSpan(i * 40, 40), wide.AsSpan(i * 40, 40)).Processed == 40);
        });
        var merged = new ControlledExactMoments(generous);
        foreach (var chunk in chunks) Require(merged.TryMerge(chunk) == DRNumberOperationStatus.Success);
        var reference = new ExactMoments(); reference.AddRange(wide, wide);
        foreach (var rounding in Enum.GetValues<Rounding>())
        {
            Require(serial.Snapshot().ToStatistics128(rounding) == reference.Snapshot().ToStatistics128(rounding));
            Require(merged.Snapshot().ToStatistics128(rounding) == serial.Snapshot().ToStatistics128(rounding));
            using var active = new CancellationTokenSource();
            Require(DRNumber128.Sum(wide, rounding, active.Token) == DRNumber128.Sum(wide, rounding));
            Require(DRNumber128.DotProduct(wide, wide, rounding, active.Token) == DRNumber128.DotProduct(wide, wide, rounding));
            Require(Statistics128.Summarize(wide, wide, rounding, active.Token) == Statistics128.Summarize(wide, wide, rounding));
        }
        try { _ = DRNumber64.Sum(values, Rounding.Binary, cancelled); throw new Exception("Missing cancellation"); }
        catch (OperationCanceledException) { }
        var random = new Random(0xB37);
        var inputLimits = new ExactResourceLimits(1, 20000, 20000, 20000, 40000);
        var scratch = new ControlledExactAccumulator(inputLimits);
        for (int i = 0; i < 256; i++)
        {
            long n = random.NextInt64(-1000000, 1000000), d = random.NextInt64(1, 1000000);
            int scale = random.Next(-1200, 1000);
            BigInteger bn = (BigInteger)n << Math.Max(0, scale);
            BigInteger bd = (BigInteger)d << Math.Max(0, -scale);
            var a = DRNumber64.FromFraction(bn, bd, Rounding.Binary);
            var b = DRNumber128.FromFraction(bn, bd, Rounding.Binary);
            scratch.Clear();
            Require(scratch.TryAdd(a) == DRNumberOperationStatus.Success && scratch.ToFraction() == a.AsFraction());
            scratch.Clear();
            Require(scratch.TryAdd(b) == DRNumberOperationStatus.Success && scratch.ToFraction() == b.AsFraction());
        }
        controlled.Clear();
        Require(controlled.TryAdd(DRNumber128.FromBigInteger(BigInteger.One << 12000)) == DRNumberOperationStatus.BudgetExceeded && controlled.Count == 0);
        Fuzz();
        Console.WriteLine("PASS bounded parsing and controlled exact state, prefix rejection, cancellation, partition merge and snapshots");
    }

    private static void Fuzz()
    {
        var generous = new DRNumberParseLimits(4096, 1024, 1024, 1024, 500, 8192, 100_000_000);
        var random = new Random(0xB37A);
        for (int i = 0; i < 512; i++)
        {
            long n = random.NextInt64(-1_000_000, 1_000_000);
            long d = random.NextInt64(1, 1_000_000);
            string text = FormattableString.Invariant($"{n}/{d}");
            byte[] utf8 = System.Text.Encoding.UTF8.GetBytes(text);
            foreach (var rounding in Enum.GetValues<Rounding>())
            {
                var expected64 = DRNumber64.FromFraction(n, d, rounding);
                var expected128 = DRNumber128.FromFraction(n, d, rounding);
                Require(DRNumber64.TryParseBounded(text, generous, rounding, out var a) == DRNumberOperationStatus.Success && a.Bits == expected64.Bits);
                Require(DRNumber64.TryParseBounded(utf8, generous, rounding, out a) == DRNumberOperationStatus.Success && a.Bits == expected64.Bits);
                Require(DRNumber128.TryParseBounded(text, generous, rounding, out var b) == DRNumberOperationStatus.Success && b.Bits == expected128.Bits);
                Require(DRNumber128.TryParseBounded(utf8, generous, rounding, out b) == DRNumberOperationStatus.Success && b.Bits == expected128.Bits);
                // The input-length limit is independent of every other admission parameter.
                var shortLimit = new DRNumberParseLimits(text.Length - 1, 1024, 1024, 1024, 500, 8192, 100_000_000);
                Require(DRNumber64.TryParseBounded(utf8, shortLimit, rounding, out a) == DRNumberOperationStatus.InputLimitExceeded && a == DRNumber64.Zero);
                Require(DRNumber128.TryParseBounded(text, shortLimit, rounding, out b) == DRNumberOperationStatus.InputLimitExceeded && b == DRNumber128.Zero);
            }
            byte[] invalid = new byte[random.Next(1, 32)];
            random.NextBytes(invalid);
            invalid[0] = 0xff;
            Require(DRNumber64.TryParseBounded(invalid, generous, Rounding.Binary, out _) == DRNumberOperationStatus.InvalidInput);
            Require(DRNumber128.TryParseBounded(invalid, generous, Rounding.BestFraction, out _) == DRNumberOperationStatus.InvalidInput);
        }
        for (int i = 0; i < 128; i++)
        {
            long coefficient = random.NextInt64(-100000, 100000);
            int exponent = random.Next(-25, 26);
            BigInteger n = coefficient * BigInteger.Pow(10, Math.Max(0, exponent));
            BigInteger d = BigInteger.Pow(10, Math.Max(0, -exponent));
            string text = FormattableString.Invariant($"{coefficient}e{exponent}");
            foreach (var rounding in Enum.GetValues<Rounding>())
            {
                Require(DRNumber64.TryParseBounded(text, generous, rounding, out var a) == DRNumberOperationStatus.Success && a.Bits == DRNumber64.FromFraction(n, d, rounding).Bits);
                Require(DRNumber128.TryParseBounded(System.Text.Encoding.UTF8.GetBytes(text), generous, rounding, out var b) == DRNumberOperationStatus.Success && b.Bits == DRNumber128.FromFraction(n, d, rounding).Bits);
            }
        }
        Require(DRNumber64.TryParseBounded("١", generous, Rounding.Binary, out _) == DRNumberOperationStatus.InvalidInput);
        Require(DRNumber128.TryParseBounded("1,234"u8, generous, Rounding.BestFraction, out _) == DRNumberOperationStatus.InvalidInput);
        foreach (int width in new[] { 64, 128 })
        {
            for (int trial = 0; trial < 64; trial++)
            {
                int cap = random.Next(1, 32);
                var limits = new ExactResourceLimits(cap, random.Next(8, 160), random.Next(8, 160), random.Next(24, 200), random.Next(24, 240));
                var state = new ControlledExactAccumulator(limits);
                (BigInteger N, BigInteger D) expected = (0, 1);
                for (int j = 0; j < 40; j++)
                {
                    long an = random.Next(-1024, 1024), ad = random.Next(1, 256);
                    long bn = random.Next(-1024, 1024), bd = random.Next(1, 256);
                    bool product = (j & 1) != 0;
                    DRNumberOperationStatus status;
                    (BigInteger N, BigInteger D) x, y;
                    long before = state.Count;
                    if (width == 64)
                    {
                        var a = DRNumber64.FromFraction(an, ad);
                        var b = DRNumber64.FromFraction(bn, bd);
                        x = a.AsFraction(); y = b.AsFraction();
                        status = product ? state.TryAddProduct(a, b) : state.TryAdd(a);
                    }
                    else
                    {
                        var a = DRNumber128.FromFraction(an, ad);
                        var b = DRNumber128.FromFraction(bn, bd);
                        x = a.AsFraction(); y = b.AsFraction();
                        status = product ? state.TryAddProduct(a, b) : state.TryAdd(a);
                    }
                    if (status == DRNumberOperationStatus.Success)
                    {
                        if (product) x = (x.N * y.N, x.D * y.D);
                        BigInteger numerator = expected.N * x.D + x.N * expected.D;
                        BigInteger denominator = expected.D * x.D;
                        BigInteger gcd = BigInteger.GreatestCommonDivisor(numerator, denominator);
                        expected = (numerator / gcd, denominator / gcd);
                        Require(state.Count == before + 1 && state.Count <= cap);
                        Require(BigInteger.Abs(expected.N).GetBitLength() <= limits.MaxNumeratorBits && expected.D.GetBitLength() <= limits.MaxDenominatorBits);
                    }
                    else Require(status == DRNumberOperationStatus.BudgetExceeded && state.Count == before);
                    Require(state.ToFraction() == expected);
                }
            }
        }
        foreach (int width in new[] { 64, 128 })
        {
            for (int trial = 0; trial < 32; trial++)
            {
                var limits = new ExactResourceLimits(random.Next(1, 16), random.Next(8, 128), random.Next(8, 128), random.Next(16, 200), random.Next(32, 500));
                var moments = new ControlledExactMoments(limits);
                (BigInteger N, BigInteger D)[] totals = [(0, 1), (0, 1), (0, 1), (0, 1), (0, 1)];
                (BigInteger N, BigInteger D)? first = null;
                long count = 0;
                for (int j = 0; j < 24; j++)
                {
                    long an = random.Next(-100, 100), ad = random.Next(1, 64);
                    long bn = random.Next(-100, 100), bd = random.Next(1, 64);
                    (BigInteger N, BigInteger D) a, b;
                    DRNumberOperationStatus status;
                    if (width == 64)
                    {
                        var x = DRNumber64.FromFraction(an, ad); var y = DRNumber64.FromFraction(bn, bd);
                        a = x.AsFraction(); b = y.AsFraction(); status = moments.TryAdd(x, y);
                    }
                    else
                    {
                        var x = DRNumber128.FromFraction(an, ad); var y = DRNumber128.FromFraction(bn, bd);
                        a = x.AsFraction(); b = y.AsFraction(); status = moments.TryAdd(x, y);
                    }
                    if (status == DRNumberOperationStatus.Success)
                    {
                        first ??= a;
                        count++;
                        totals[0] = Add(totals[0], a); totals[1] = Add(totals[1], b);
                        totals[2] = Add(totals[2], (a.N * a.N, a.D * a.D));
                        totals[3] = Add(totals[3], (b.N * b.N, b.D * b.D));
                        totals[4] = Add(totals[4], (a.N * b.N, a.D * b.D));
                        Require(moments.StateBits <= limits.MaxStateBits && count <= limits.MaxCount);
                    }
                    else Require(status == DRNumberOperationStatus.BudgetExceeded);
                    var snapshot = moments.Snapshot();
                    Require(snapshot.Count == count && snapshot.FirstX == first && snapshot.SumX == totals[0] && snapshot.SumY == totals[1] &&
                        snapshot.SumXX == totals[2] && snapshot.SumYY == totals[3] && snapshot.SumXY == totals[4]);
                }
            }
        }

        static (BigInteger, BigInteger) Add((BigInteger N, BigInteger D) a, (BigInteger N, BigInteger D) b)
        {
            var n = a.N * b.D + b.N * a.D;
            var d = a.D * b.D;
            var gcd = BigInteger.GreatestCommonDivisor(n, d);
            return (n / gcd, d / gcd);
        }
        Console.WriteLine("PASS deterministic resource fuzz: 640 text pairs, 5120 sum/product attempts and 1536 moment attempts (seed 0xB37A)");
    }

    private static void Require(bool condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!condition) throw new Exception($"Resource control check failed at line {line}");
    }
}
