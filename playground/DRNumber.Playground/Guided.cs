using DRNumber.Examples;

namespace DRNumber.Playground;

internal static class Guided
{
    internal static Dictionary<string, string> Run(int width, Rounding policy, string application, string first, string second)
    {
        return application switch
        {
            "engineering" => Engine.Calculate("arithmetic", width, policy == Rounding.Binary, "multiply", first, "127/5"),
            "finance" => Invoice(width, policy, SourceText.Parse(first), SourceText.Parse(second)),
            "statistics" => Stats(width, policy, SourceText.List(first)),
            "geometry" => Geometry(width, policy, SourceText.List(first)),
            "scientific" => Engine.Calculate("rounding", width, policy == Rounding.Binary, "", first, ""),
            "data" => Engine.Calculate("reduction", width, policy == Rounding.Binary, "sum", first, ""),
            _ => throw new ArgumentException("Choose a guided application.")
        };
    }

    private static Dictionary<string, string> Invoice(int width, Rounding policy, Fraction price, Fraction quantity)
    {
        var line = price * quantity;
        var total = 3 * line;
        var encoded = width == 64
            ? new Fraction(DRNumber64.Multiply(DRNumber64.Multiply(price.To64(policy), quantity.To64(policy), policy), DRNumber64.FromInt64(3), policy).AsFraction())
            : new Fraction(DRNumber128.Multiply(DRNumber128.Multiply(price.To128(policy), quantity.To128(policy), policy), DRNumber128.FromInt64(3), policy).AsFraction());
        return new()
        {
            ["Exact individual charge"] = Engine.Display(line),
            ["Rounded individual cents × 3"] = Engine.Display(new Fraction((line * 100).RoundInteger() * 3, 1)),
            ["Exact total before settlement"] = Engine.Display(total),
            ["Rounded invoice cents"] = Engine.Display(new Fraction((total * 100).RoundInteger(), 1)),
            [$"DRNumber{width} total before settlement"] = Engine.Display(encoded),
            [$"DRNumber{width} invoice cents"] = Engine.Display(new Fraction((encoded * 100).RoundInteger(), 1))
        };
    }

    private static Dictionary<string, string> Stats(int width, Rounding policy, Fraction[] x)
    {
        var mean = x.Aggregate(Fraction.Zero, (sum, v) => sum + v) / x.Length;
        var variance = x.Select(v => (v - mean) * (v - mean)).Aggregate(Fraction.Zero, (sum, v) => sum + v) / x.Length;
        var encoded = width == 64
            ? new Fraction(Statistics64.PopulationVariance(Array.ConvertAll(x, v => v.To64(policy)), policy).AsFraction())
            : new Fraction(Statistics128.PopulationVariance(Array.ConvertAll(x, v => v.To128(policy)), policy).AsFraction());
        return new()
        {
            ["Exact mean"] = Engine.Display(mean),
            ["Exact population variance"] = Engine.Display(variance),
            [$"DRNumber{width} population variance"] = Engine.Display(encoded),
            ["Absolute error against the source"] = Engine.Display((encoded - variance).Abs())
        };
    }

    private static Dictionary<string, string> Geometry(int width, Rounding policy, Fraction[] p)
    {
        if (p.Length != 6) throw new FormatException("Enter six coordinates: ax, ay, bx, by, cx, cy.");
        int reference = Orient(p);
        Fraction[] stored;
        int sign;
        if (width == 64)
        {
            var a = Array.ConvertAll(p, v => v.To64(policy));
            sign = Predicates.Orient2D(a[0], a[1], a[2], a[3], a[4], a[5]);
            stored = Array.ConvertAll(a, v => new Fraction(v.AsFraction()));
        }
        else
        {
            var a = Array.ConvertAll(p, v => v.To128(policy));
            sign = Predicates.Orient2D(a[0], a[1], a[2], a[3], a[4], a[5]);
            stored = Array.ConvertAll(a, v => new Fraction(v.AsFraction()));
        }
        return new()
        {
            ["Exact source orientation"] = reference.ToString(),
            ["Exact stored coordinate orientation"] = Orient(stored).ToString(),
            [$"DRNumber{width} Orient2D"] = sign.ToString()
        };
    }

    private static int Orient(Fraction[] p) =>
        ((p[2] - p[0]) * (p[5] - p[1]) - (p[3] - p[1]) * (p[4] - p[0])).N.Sign;
}
