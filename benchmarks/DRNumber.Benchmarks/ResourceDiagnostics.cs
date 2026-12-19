using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using DRNumber;

internal static class ResourceDiagnostics
{
    internal static void Run(int width, int count, string shape)
    {
        if (count < 1 || count > 1024) throw new ArgumentOutOfRangeException(nameof(count));
        var legacy = new ExactAccumulator();
        var controlled = new ControlledExactAccumulator(new(count, 16384, 16384, 32768, 32768));
        long initial = GC.GetTotalMemory(true), peak = initial;
        long peakN = 0, peakD = 0, peakState = 0, peakCapacity = 0, peakControlled = 0, peakIntermediate = 0;
        for (int i = 0; i < count; i++)
        {
            int denominator = shape switch { "changing" => 1009 + i * 6, "shared" => 1009, "mixed" => i % 2 == 0 ? 256 : 1009, _ => throw new ArgumentException("Unknown shape.") };
            DRNumberOperationStatus status;
            var previous = controlled.ToFraction();
            (BigInteger N, BigInteger D) operand;
            if (width == 64)
            {
                var value = DRNumber64.FromFraction(i % 11 - 5, denominator);
                legacy.Add(value);
                operand = value.AsFraction();
                status = controlled.TryAdd(value);
            }
            else if (width == 128)
            {
                var value = DRNumber128.FromFraction(i % 11 - 5, denominator);
                legacy.Add(value);
                operand = value.AsFraction();
                status = controlled.TryAdd(value);
            }
            else throw new ArgumentOutOfRangeException(nameof(width));
            if (status != DRNumberOperationStatus.Success) throw new InvalidOperationException("Diagnostic budget rejected a fixture.");
            var exact = legacy.ToFraction();
            var bounded = controlled.ToFraction();
            if (exact != bounded) throw new InvalidOperationException("Exact prefix mismatch.");
            peakIntermediate = Math.Max(peakIntermediate, IntermediateBits(previous, operand));
            peakN = Math.Max(peakN, BigInteger.Abs(exact.N).GetBitLength());
            peakD = Math.Max(peakD, exact.D.GetBitLength());
            peakState = Math.Max(peakState, controlled.StateBits);
            peakCapacity = Math.Max(peakCapacity, LegacyCapacity(legacy));
            peakControlled = Math.Max(peakControlled, IntegerPayload(bounded.N) + IntegerPayload(bounded.D));
            if (i % 32 == 31 || i == count - 1) peak = Math.Max(peak, GC.GetTotalMemory(true));
        }
        long retainedLegacy = LegacyCapacity(legacy);
        var fraction = controlled.ToFraction();
        long retainedControlled = IntegerPayload(fraction.N) + IntegerPayload(fraction.D);
        legacy.Clear(); controlled.Clear();
        long afterClear = LegacyCapacity(legacy);
        var cleared = controlled.ToFraction();
        Console.WriteLine(FormattableString.Invariant($"{width},{count},{shape},{peakN},{peakD},{peakState},{peakCapacity},{peakControlled},{retainedLegacy},{retainedControlled},{afterClear},{IntegerPayload(cleared.N) + IntegerPayload(cleared.D)},{initial},{peak},{peakIntermediate}"));
        GC.KeepAlive(legacy); GC.KeepAlive(controlled);
    }

    // Reconstruct the reduced-denominator cross products from the public exact
    // fractions. This measures their value bit lengths, not BCL scratch space.
    private static long IntermediateBits((BigInteger N, BigInteger D) a, (BigInteger N, BigInteger D) b)
    {
        if (a.N.IsZero || b.N.IsZero) return Math.Max(Math.Max(BigInteger.Abs(a.N).GetBitLength(), a.D.GetBitLength()),
            Math.Max(BigInteger.Abs(b.N).GetBitLength(), b.D.GetBitLength()));
        BigInteger gcd = BigInteger.GreatestCommonDivisor(a.D, b.D);
        BigInteger left = a.N * (b.D / gcd), right = b.N * (a.D / gcd);
        BigInteger denominator = a.D * (b.D / gcd);
        return Math.Max(denominator.GetBitLength(), Math.Max(BigInteger.Abs(left + right).GetBitLength(),
            Math.Max(BigInteger.Abs(left).GetBitLength(), BigInteger.Abs(right).GetBitLength())));
    }

    internal static void RunHeap(int width, int count, string shape, string mode)
    {
        if (count < 1 || count > 1024 || mode is not ("legacy" or "controlled")) throw new ArgumentOutOfRangeException(nameof(count));
        var legacy = mode == "legacy" ? new ExactAccumulator() : null;
        var controlled = mode == "controlled" ? new ControlledExactAccumulator(new(count, 16384, 16384, 32768, 32768)) : null;
        long initial = GC.GetTotalMemory(true), peak = initial;
        for (int i = 0; i < count; i++)
        {
            int denominator = shape switch { "changing" => 1009 + i * 6, "shared" => 1009, "mixed" => i % 2 == 0 ? 256 : 1009, _ => throw new ArgumentException("Unknown shape.") };
            if (width == 64)
            {
                var value = DRNumber64.FromFraction(i % 11 - 5, denominator);
                if (legacy is not null) legacy.Add(value);
                else if (controlled!.TryAdd(value) != DRNumberOperationStatus.Success) throw new InvalidOperationException("Diagnostic budget rejected a fixture.");
            }
            else if (width == 128)
            {
                var value = DRNumber128.FromFraction(i % 11 - 5, denominator);
                if (legacy is not null) legacy.Add(value);
                else if (controlled!.TryAdd(value) != DRNumberOperationStatus.Success) throw new InvalidOperationException("Diagnostic budget rejected a fixture.");
            }
            else throw new ArgumentOutOfRangeException(nameof(width));
            if (i % 32 == 31 || i == count - 1) peak = Math.Max(peak, GC.GetTotalMemory(true));
        }
        long retained = GC.GetTotalMemory(true);
        legacy?.Clear(); controlled?.Clear();
        long cleared = GC.GetTotalMemory(true);
        Console.WriteLine(FormattableString.Invariant($"{width},{count},{shape},{mode},{initial},{peak},{retained},{cleared}"));
        GC.KeepAlive(legacy); GC.KeepAlive(controlled);
    }

    private static long LegacyCapacity(ExactAccumulator accumulator)
    {
        var buffer = typeof(ExactAccumulator).GetField("sum", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(accumulator);
        if (buffer is null) return 0;
        return buffer.GetType().GetFields(BindingFlags.NonPublic | BindingFlags.Instance)
            .Where(field => field.FieldType == typeof(ulong[])).Sum(field => ((ulong[])field.GetValue(buffer)!).LongLength * sizeof(ulong));
    }

    private static long IntegerPayload(BigInteger value)
    {
        var array = typeof(BigInteger).GetFields(BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(field => field.FieldType.IsArray).GetValue(value) as Array;
        return array is null ? 0 : array.LongLength * Marshal.SizeOf(array.GetType().GetElementType()!);
    }
}
