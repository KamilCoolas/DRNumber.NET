using DRNumber;
using DRNumber.Examples;
using DRNumber.Playground;

int checks = 0;
void Equal<T>(T actual, T expected)
{
    if (!EqualityComparer<T>.Default.Equals(actual, expected))
        throw new InvalidOperationException($"Expected {expected}; received {actual}.");
    checks++;
}

void Throws<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { checks++; return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}

Equal(SourceText.Parse("-3/7@12"), Fraction.Scaled(-3, 7, 12));
Equal(SourceText.Parse("-.25e-2"), new Fraction(-1, 400));
Equal(SourceText.Parse("0.1", "decimal"), new Fraction(1, 10));
Equal(SourceText.Parse("0.1", "binary64"), new Fraction(3602879701896397, 36028797018963968));
Equal(Fraction.FromDouble(-double.Epsilon), Fraction.Scaled(-1, 1, -1074));
Equal(Fraction.Scaled(3, 1, -1075).ToDouble(), double.Epsilon * 2);
Equal(new Fraction(5, 2).RoundInteger(), new System.Numerics.BigInteger(2));
Equal(new Fraction(-7, 2).RoundInteger(), new System.Numerics.BigInteger(-4));
Throws<FormatException>(() => SourceText.Parse("7e1501"));
foreach (string sourceKind in new[] { "exact", "decimal", "binary64" })
{
    Throws<FormatException>(() => SourceText.Parse(new string('0', 81) + "1", sourceKind));
    Throws<FormatException>(() => SourceText.Parse("0e1501", sourceKind));
    Throws<FormatException>(() => SourceText.Parse(new string(' ', 192) + "1", sourceKind));
}
Throws<FormatException>(() => Engine.Calculate("reduction", 128, false, "dot", "1/1@16390", "1/1@16390"));
Throws<FormatException>(() => SourceText.Parse("1@16601"));
Throws<FormatException>(() => SourceText.Parse(new string('1', 81)));
Throws<FormatException>(() => SourceText.Parse("1,000"));
Throws<FormatException>(() => SourceText.List("2^16400, 2^16400"));
Throws<DivideByZeroException>(() => SourceText.Parse("1/0"));

const string labLimits = "128,40,40,40,100,1024,2000000,2,128,128,256,256";
foreach (int width in new[] { 64, 128 })
{
    var lab = Engine.Calculate("resource", width, false, "sum", "1/7,1/3,1/11", labLimits);
    Equal(lab["Status"], "BudgetExceeded");
    Equal(lab["Processed"], "2");
    Equal(lab.ContainsKey("Result word"), false);
    Equal(Engine.Calculate("resource", width, true, "parse", "1/7", labLimits)["Status"], "Success");
}

foreach (int width in new[] { 64, 128 })
{
    string raw = "0x" + "4".PadRight(width / 4, '0');
    var document = Engine.Calculate("bits", width, false, "", raw, "");
    Equal(document["Input encoding"], "Noncanonical zero normalized by the library");
    Equal(document["Stored fraction"], "0");
    Equal(document["Operand size"], $"{width / 8} bytes");
    Equal(document["Bit fields"].Split('|').Sum(part => part.Split(':')[1].Length), width);

    string near = "1000000000000000000000000000007/7000000000000000000000000000000";
    Fraction source = SourceText.Parse(near);
    foreach (var policy in new[] { Rounding.BestFraction, Rounding.Binary })
    {
        string expected = width == 64 ? source.To64(policy).ToString("R", null) : source.To128(policy).ToString("R", null);
        Equal(Engine.Calculate("number", width, policy == Rounding.Binary, "exact", near, "")["Raw word"], expected);
        var arithmetic = Engine.Calculate("arithmetic", width, policy == Rounding.Binary, "remainder", "-7/3", "1/2");
        Equal(arithmetic["Exact source result"], "-1/3");
        Equal(arithmetic[$"DRNumber{width} final rounding error"], "0");
    }

    var result = Engine.Calculate("reduction", width, false, "sum", "2^900, 1/3, -1@900", "");
    Equal(result["Sequential rounded arithmetic"], "0");
    Equal(result["Exact-intermediate result after encoding"], "1/3");
    Equal(result["Exact-or-fail succeeds"], "Yes");
    Equal(Engine.Calculate("reduction", width, false, "dot", "1/3, 2/3", "3, 6")["Exact source result"], "5");
    Equal(Engine.Calculate("guided", width, false, "finance", "0.05", "1/3")[$"DRNumber{width} invoice cents"], "5");
}

var best = Engine.Calculate("rounding", 64, false, "", "1000000000000000000000000000007/7000000000000000000000000000000", "");
Equal(best["BestFraction stored fraction"], "1/7");
Equal(SourceText.Parse(best["BestFraction absolute error"]).CompareTo(SourceText.Parse(best["Binary absolute error"])), -1);
Throws<OverflowException>(() => Engine.Calculate("number", 64, false, "exact", "2^1100", ""));
Equal(Engine.Calculate("number", 64, false, "exact", "2^-1074", "")["Conversion status"], "Rounded to zero (underflow)");
// Independent whole-format search for both competitive sum results.
foreach (bool shared in new[] { true, false })
{
    var inputs = Enumerable.Range(0, shared ? 64 : 16)
        .Select(i => new Fraction((i % 5 == 0 ? -1 : 1) * (2 * i + 1), shared ? 1009 : 1009 + i * 6)).ToArray();
    var exact = inputs.Aggregate(Fraction.Zero, (sum, x) => sum + x);
    Equal((UInt128)DRNumber64.Sum(Array.ConvertAll(inputs, x => x.To64())).Bits,
        Oracle.Nearest(exact.N, exact.D, new Layout(51, 1023, 28, 6), fullSweep: true));
    Equal(DRNumber128.Sum(Array.ConvertAll(inputs, x => x.To128())).Bits,
        Oracle.Nearest(exact.N, exact.D, new Layout(111, 16383, 58, 10), fullSweep: true));
}

Console.WriteLine($"PASS {checks} desktop checks of Playground calculations");
