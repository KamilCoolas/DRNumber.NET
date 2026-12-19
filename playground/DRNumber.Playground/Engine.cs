using System.Globalization;
using System.Numerics;
using System.Reflection;
using DRNumber.Examples;

namespace DRNumber.Playground;

internal static class Engine
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    internal static string Version => typeof(DRNumber64).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
        .InformationalVersion;

    internal static Dictionary<string, string> Calculate(string module, int width, bool binary, string operation,
        string first, string second)
    {
        if (width is not (64 or 128)) throw new ArgumentOutOfRangeException(nameof(width));
        var policy = binary ? Rounding.Binary : Rounding.BestFraction;
        return module switch
        {
            "number" => Number(width, policy, operation, first),
            "bits" => Number(width, policy, "raw", first),
            "arithmetic" => Arithmetic(policy, operation, SourceText.Parse(first), SourceText.Parse(second)),
            "rounding" => ComparePolicies(width, SourceText.Parse(first)),
            "reduction" => Reduce(width, policy, operation, first, second),
            "resource" => Resource(width, policy, operation, first, second),
            "guided" => Guided.Run(width, policy, operation, first, second),
            _ => throw new ArgumentException("Choose a supported module.")
        };
    }

    private static Dictionary<string, string> Resource(int width, Rounding policy, string operation, string input, string settings)
    {
        if (input.Length > 3088 || settings.Length > 192) throw new FormatException("Lab input is too long.");
        var parts = settings.Split(',');
        if (parts.Length != 12) throw new FormatException("Provide twelve comma-separated integer limits.");
        var limits = Array.ConvertAll(parts, part => int.Parse(part, NumberStyles.None, Culture));
        if (limits.Any(value => value > 100_000_000)) throw new FormatException("Lab limit exceeds the browser ceiling.");
        var parse = new DRNumberParseLimits(limits[0], limits[1], limits[2], limits[3], limits[4], limits[5], limits[6]);
        var exact = new ExactResourceLimits(limits[7], limits[8], limits[9], limits[10], limits[11]);
        var operands = operation == "parse" ? new[] { input } : input.Split(',');
        if (operands.Length > 256) throw new FormatException("The Lab accepts up to 256 operands.");
        var state = new ControlledExactAccumulator(exact);
        var status = DRNumberOperationStatus.Success;
        int accepted = 0;
        string? word = null;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        foreach (var operand in operands)
        {
            if (width == 64)
            {
                status = DRNumber64.TryParseBounded(operand, parse, policy, out var value);
                if (status == DRNumberOperationStatus.Success)
                {
                    if (operation == "parse") word = value.ToString("R");
                    else status = state.TryAdd(value);
                }
            }
            else
            {
                status = DRNumber128.TryParseBounded(operand, parse, policy, out var value);
                if (status == DRNumberOperationStatus.Success)
                {
                    if (operation == "parse") word = value.ToString("R");
                    else status = state.TryAdd(value);
                }
            }
            if (status != DRNumberOperationStatus.Success) break;
            accepted++;
        }
        var result = new Dictionary<string, string>
        {
            ["Status"] = status.ToString(), ["Processed"] = accepted.ToString(Culture),
            ["Elapsed milliseconds"] = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds.ToString("F3", Culture)
        };
        if (operation != "parse")
        {
            var (n, d) = state.ToFraction();
            result["Accepted state numerator bits"] = BigInteger.Abs(n).GetBitLength().ToString(Culture);
            result["Accepted state denominator bits"] = d.GetBitLength().ToString(Culture);
            result["Accepted state bits"] = state.StateBits.ToString(Culture);
            if (status == DRNumberOperationStatus.Success)
                word = width == 64 ? state.ToDRNumber64(policy).ToString("R") : state.ToDRNumber128(policy).ToString("R");
        }
        if (word is not null) result["Result word"] = word;
        return result;
    }

    private static Dictionary<string, string> Number(int width, Rounding policy, string kind, string text)
    {
        UInt128? raw = kind == "raw" ? SourceText.RawWord(text, width) : null;
        Encoded value;
        Fraction source;
        if (raw is null)
        {
            source = SourceText.Parse(text, kind);
            value = Encode(width, source, policy);
        }
        else
        {
            value = Decode(width, raw.Value);
            source = value.Fraction;
        }
        var result = Describe(width, value);
        result["Original input"] = text;
        result["Exact source"] = Display(source);
        result["Absolute representation error"] = Display((value.Fraction - source).Abs());
        if (!source.N.IsZero)
            result["True relative error"] = Display(((value.Fraction - source) / source).Abs());
        result["Exact-or-fail conversion succeeds"] = Yes(width == 64
            ? DRNumber64.TryFromFractionExact(source.N, source.D, out _)
            : DRNumber128.TryFromFractionExact(source.N, source.D, out _));
        result["Conversion status"] = value.Fraction == source ? "Exact" :
            value.Fraction.N.IsZero ? "Rounded to zero (underflow)" : "Rounded";
        if (raw is not null)
        {
            result["Input raw word"] = Hex(raw.Value, width);
            result["Input encoding"] = raw.Value == value.Bits ?
                value.Canonical ? "Canonical" : "Valid noncanonical alias" :
                "Noncanonical zero normalized by the library";
            result["Bit fields"] = FormatBits(raw.Value, width).Fields;
            result["Decoded expression"] = FormatBits(raw.Value, width).Expression;
        }
        double binary64 = source.ToDouble();
        result["Double"] = double.IsFinite(binary64) ? binary64.ToString("R", Culture) : "Overflow";
        if (double.IsFinite(binary64)) result["Double stored fraction"] = Display(Fraction.FromDouble(binary64));
        result["Decimal"] = Capture(() => source.ToDecimal().ToString("G29", Culture));
        return result;
    }

    private static Dictionary<string, string> Describe(int width, Encoded word)
    {
        var decoded = FormatBits(word.Bits, width);
        return new()
        {
            ["Stored fraction"] = Display(word.Fraction),
            ["Decimal display (rounded to 12 places, or scientific)"] = word.Decimal,
            ["Representation"] = decoded.Mode,
            ["Raw word"] = Hex(word.Bits, width),
            ["Bit fields"] = decoded.Fields,
            ["Decoded expression"] = decoded.Expression,
            ["Canonical word"] = Yes(word.Canonical),
            ["Operand size"] = $"{width / 8} bytes"
        };
    }

    private static Dictionary<string, string> ComparePolicies(int width, Fraction source)
    {
        var results = new Dictionary<string, string> { ["Exact source"] = Display(source) };
        foreach (var policy in new[] { Rounding.BestFraction, Rounding.Binary })
        {
            var word = Encode(width, source, policy);
            results[$"{policy} stored fraction"] = Display(word.Fraction);
            results[$"{policy} absolute error"] = Display((word.Fraction - source).Abs());
            results[$"{policy} word"] = Hex(word.Bits, width);
        }
        return results;
    }

    private static Dictionary<string, string> Arithmetic(Rounding policy, string operation, Fraction x, Fraction y)
    {
        Fraction reference = Operate(operation, x, y);
        var results = new Dictionary<string, string> { ["Exact source result"] = Display(reference) };
        foreach (int width in new[] { 64, 128 })
        {
            string label = $"DRNumber{width}";
            try
            {
                var a = Encode(width, x, policy);
                var b = Encode(width, y, policy);
                var idealStored = Operate(operation, a.Fraction, b.Fraction);
                Encoded actual = width == 64
                    ? EncodeWord(Operate64(operation, DRNumber64.FromBits((ulong)a.Bits), DRNumber64.FromBits((ulong)b.Bits), policy))
                    : EncodeWord(Operate128(operation, DRNumber128.FromBits(a.Bits), DRNumber128.FromBits(b.Bits), policy));
                results[$"{label} exact stored-operand result"] = Display(idealStored);
                results[$"{label} result"] = Display(actual.Fraction);
                results[$"{label} input error"] = Display((idealStored - reference).Abs());
                results[$"{label} final rounding error"] = Display((actual.Fraction - idealStored).Abs());
                results[$"{label} total error"] = Display((actual.Fraction - reference).Abs());
                results[$"{label} exact on stored operands"] = Yes(actual.Fraction == idealStored);
                results[$"{label} mode and word"] = $"{FormatBits(actual.Bits, width).Mode}, {Hex(actual.Bits, width)}";
            }
            catch (ArithmeticException ex) { results[label] = ex.Message; }
        }

        double dx = x.ToDouble(), dy = y.ToDouble();
        results["Double"] = Capture(() => Conventional(OperateGeneric(operation, dx, dy), Fraction.FromDouble));
        results["Decimal"] = Capture(() => Conventional(OperateGeneric(operation, x.ToDecimal(), y.ToDecimal()), Fraction.FromDecimal));
        return results;

        string Conventional<T>(T actual, Func<T, Fraction> decode)
        {
            Fraction stored = decode(actual);
            return $"{Display(stored)}; absolute error {Display((stored - reference).Abs())}";
        }
    }

    private static Dictionary<string, string> Reduce(int width, Rounding policy, string operation, string first, string second)
    {
        var source = SourceText.List(first);
        bool dot = operation == "dot";
        var weights = dot ? SourceText.List(second) : [];
        if (dot && source.Length != weights.Length) throw new FormatException("Both lists must have the same number of values.");
        if (dot) SourceText.CheckGrowth(source.Concat(weights));
        var exact = Fraction.Zero;
        for (int i = 0; i < source.Length; i++) exact += dot ? source[i] * weights[i] : source[i];
        var left = new ExactAccumulator();
        var right = new ExactAccumulator();
        Fraction sequential;
        Encoded result;
        bool exactFits;
        int half = source.Length / 2;
        if (width == 64)
        {
            var x = Array.ConvertAll(source, value => value.To64(policy));
            var y = Array.ConvertAll(weights, value => value.To64(policy));
            SourceText.CheckGrowth(x.Concat(y).Select(value => new Fraction(value.AsFraction())));
            var sum = DRNumber64.Zero;
            for (int i = 0; i < x.Length; i++)
                sum = DRNumber64.Add(sum, dot ? DRNumber64.Multiply(x[i], y[i], policy) : x[i], policy);
            sequential = new(sum.AsFraction());
            if (dot)
            {
                left.AddProducts(x.AsSpan(0, half), y.AsSpan(0, half));
                right.AddProducts(x.AsSpan(half), y.AsSpan(half));
                result = EncodeWord(DRNumber64.DotProduct(x, y, policy));
                exactFits = DRNumber64.TryDotProductExact(x, y, out _);
            }
            else
            {
                left.AddRange(x.AsSpan(0, half));
                right.AddRange(x.AsSpan(half));
                result = EncodeWord(DRNumber64.Sum(x, policy));
                exactFits = DRNumber64.TrySumExact(x, out _);
            }
        }
        else
        {
            var x = Array.ConvertAll(source, value => value.To128(policy));
            var y = Array.ConvertAll(weights, value => value.To128(policy));
            SourceText.CheckGrowth(x.Concat(y).Select(value => new Fraction(value.AsFraction())));
            var sum = DRNumber128.Zero;
            for (int i = 0; i < x.Length; i++)
                sum = DRNumber128.Add(sum, dot ? DRNumber128.Multiply(x[i], y[i], policy) : x[i], policy);
            sequential = new(sum.AsFraction());
            if (dot)
            {
                left.AddProducts(x.AsSpan(0, half), y.AsSpan(0, half));
                right.AddProducts(x.AsSpan(half), y.AsSpan(half));
                result = EncodeWord(DRNumber128.DotProduct(x, y, policy));
                exactFits = DRNumber128.TryDotProductExact(x, y, out _);
            }
            else
            {
                left.AddRange(x.AsSpan(0, half));
                right.AddRange(x.AsSpan(half));
                result = EncodeWord(DRNumber128.Sum(x, policy));
                exactFits = DRNumber128.TrySumExact(x, out _);
            }
        }
        left.Merge(right);
        var stored = new Fraction(left.ToFraction());
        double total = 0, correction = 0;
        for (int i = 0; i < source.Length; i++)
        {
            double term = source[i].ToDouble() * (dot ? weights[i].ToDouble() : 1);
            double next = total + term;
            correction += Math.Abs(total) >= Math.Abs(term) ? (total - next) + term : (term - next) + total;
            total = next;
        }
        return new()
        {
            ["Exact source result"] = Display(exact),
            ["Exact stored-operand result (merged partitions)"] = Display(stored),
            ["Sequential rounded arithmetic"] = Display(sequential),
            ["Exact-intermediate result after encoding"] = Display(result.Fraction),
            ["Exact-or-fail succeeds"] = Yes(exactFits),
            ["Input error"] = Display((stored - exact).Abs()),
            ["Final encoding error"] = Display((result.Fraction - stored).Abs()),
            ["Raw word"] = Hex(result.Bits, width),
            ["Double Neumaier (rounded terms)"] = double.IsFinite(total + correction)
                ? (total + correction).ToString("R", Culture) : "Nonfinite"
        };
    }

    private static Fraction Operate(string op, Fraction x, Fraction y) => op switch
    {
        "add" => x + y, "subtract" => x - y, "multiply" => x * y, "divide" => x / y, "remainder" => x % y,
        _ => throw new ArgumentException("Choose an arithmetic operation.")
    };

    private static T OperateGeneric<T>(string op, T x, T y) where T : INumber<T> => op switch
    {
        "add" => x + y, "subtract" => x - y, "multiply" => x * y, "divide" => x / y, _ => x % y
    };

    private static DRNumber64 Operate64(string op, DRNumber64 x, DRNumber64 y, Rounding policy) => op switch
    {
        "add" => DRNumber64.Add(x, y, policy), "subtract" => DRNumber64.Subtract(x, y, policy),
        "multiply" => DRNumber64.Multiply(x, y, policy), "divide" => DRNumber64.Divide(x, y, policy),
        _ => DRNumber64.Remainder(x, y, policy)
    };

    private static DRNumber128 Operate128(string op, DRNumber128 x, DRNumber128 y, Rounding policy) => op switch
    {
        "add" => DRNumber128.Add(x, y, policy), "subtract" => DRNumber128.Subtract(x, y, policy),
        "multiply" => DRNumber128.Multiply(x, y, policy), "divide" => DRNumber128.Divide(x, y, policy),
        _ => DRNumber128.Remainder(x, y, policy)
    };

    private readonly record struct Encoded(UInt128 Bits, Fraction Fraction, bool Canonical, string Decimal);

    private static Encoded Encode(int width, Fraction input, Rounding policy) => width == 64
        ? EncodeWord(input.To64(policy)) : EncodeWord(input.To128(policy));

    private static Encoded Decode(int width, UInt128 bits) => width == 64
        ? EncodeWord(DRNumber64.FromBits((ulong)bits)) : EncodeWord(DRNumber128.FromBits(bits));

    private static Encoded EncodeWord(DRNumber64 x) => new(x.Bits, new(x.AsFraction()), DRNumber64.IsCanonical(x), Approximate(x));
    private static Encoded EncodeWord(DRNumber128 x) => new(x.Bits, new(x.AsFraction()), DRNumber128.IsCanonical(x), Approximate(x));

    private static string Approximate(DRNumber64 x) => Approximate(new Fraction(x.AsFraction()), () => x.ToString("F12", Culture));
    private static string Approximate(DRNumber128 x) => Approximate(new Fraction(x.AsFraction()), () => x.ToString("F12", Culture));

    private static string Approximate(Fraction x, Func<string> fixedFormat)
    {
        if (x.N.IsZero) return "0";
        double log = BigInteger.Log10(BigInteger.Abs(x.N)) - BigInteger.Log10(x.D);
        if (log is >= -9 and <= 12) return fixedFormat();
        double exponent = Math.Floor(log);
        return $"{(x.N.Sign < 0 ? "-" : "")}{Math.Pow(10, log - exponent).ToString("F6", Culture)}e{exponent.ToString("F0", Culture)}";
    }

    private static (string Mode, string Fields, string Expression) FormatBits(UInt128 bits, int width)
    {
        bool rational = (bits >> (width - 1)) != 0;
        bool negative = ((bits >> (width - 2)) & 1) != 0;
        string sign = negative ? "−" : "";
        int expBits = rational ? (width == 64 ? 6 : 10) : (width == 64 ? 11 : 15);
        int field = (width - 2 - expBits) / (rational ? 2 : 1);
        int shift = field * (rational ? 2 : 1);
        int storedExp = (int)((bits >> shift) & ((1U << expBits) - 1));
        UInt128 mask = (UInt128.One << field) - 1;
        string fields = $"Mode:{(rational ? 1 : 0)}|Sign:{(negative ? 1 : 0)}|Exponent:{Binary((UInt128)storedExp, expBits)}";
        if (rational)
        {
            int scale = storedExp >= 1 << (expBits - 1) ? storedExp - (1 << expBits) : storedExp;
            UInt128 n = (bits >> field) & mask, d = bits & mask;
            return ("Scaled rational", $"{fields}|Numerator:{Binary(n, field)}|Denominator:{Binary(d, field)}",
                $"{sign}({n}/{d}) × 2^{scale}");
        }
        int bias = (1 << (expBits - 1)) - 1;
        int exp = Math.Max(1, storedExp) - bias - field;
        UInt128 significand = (bits & mask) + (storedExp == 0 ? 0 : mask + 1);
        return (significand == 0 ? "Binary zero" : storedExp == 0 ? "Binary subnormal" : "Binary normal",
            $"{fields}|Fraction:{Binary(bits & mask, field)}", $"{sign}{significand} × 2^{exp}");
    }

    private static string Binary(UInt128 value, int width) =>
        string.Create(width, value, (output, word) =>
        {
            for (int i = 0; i < output.Length; i++)
                output[i] = ((word >> (output.Length - 1 - i)) & 1) == 0 ? '0' : '1';
        });

    private static string Hex(UInt128 bits, int width) => $"0x{bits.ToString($"X{width / 4}", Culture)}";
    private static string Yes(bool x) => x ? "Yes" : "No";
    private static string Capture(Func<string> f)
    {
        try { return f(); }
        catch (ArithmeticException ex) { return ex.Message; }
    }

    internal static string Display(Fraction value)
    {
        string text = value.ToString();
        return text.Length <= 600 ? text :
            $"Exact fraction exceeds display limit ({value.N.GetBitLength()} numerator bits, {value.D.GetBitLength()} denominator bits)";
    }
}
