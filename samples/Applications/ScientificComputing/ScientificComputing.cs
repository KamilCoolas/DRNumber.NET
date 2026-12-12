using PeterO.Numbers;

namespace DRNumber.Examples;

internal static class ScientificComputing
{
    internal static void Run()
    {
        (int Denominator, int Exponent)[] cases =
        [
            (1, 900), (1, 1100), (1, -900), (7, 0),
            (7, 58), (7, 59), (7, 568), (7, 569), (7, -32), (7, -33), (7, -512), (7, -513), (7, -567), (7, -568)
        ];
        foreach (var (d, exponent) in cases)
        {
            var source = Fraction.Scaled(1, d, exponent);
            bool narrow = DRNumber64.TryFromFractionExact(source.N, source.D, out _);
            bool wide = DRNumber128.TryFromFractionExact(source.N, source.D, out _);
            Console.WriteLine($"(1/{d}) × 2^{exponent}: DR64 exact={narrow}; DR128 exact={wide}");
            Example.Measure("Double ingress", source.ToDouble, Fraction.FromDouble, source, 32);
            Example.Measure("Decimal ingress", source.ToDecimal, Fraction.FromDecimal, source, 32);
            Example.Measure("ERational ingress", () => ThirdParty.ToPeter(source), ThirdParty.Decode, source, 32);
            Example.Measure("EFloat Binary128 ingress", () => ThirdParty.ToPeter(source).ToEFloat(EContext.Binary128),
                value => ThirdParty.Decode(ERational.FromEFloat(value)), source, 32);
            Example.Measure("DR64 ingress", () => source.To64(), Example.Decode, source, 32);
            Example.Measure("DR128 ingress", () => source.To128(), Example.Decode, source, 32);
        }

        Fraction initial = Fraction.Scaled(1, 7, 500);
        Fraction scale = Fraction.Scaled(1, 1, 68);
        Fraction scaled = initial * scale;
        var wideScale = scale.To128();
        var wideInitial = initial.To128();
        Example.Measure("DR128 scientific scaling", () => wideInitial * wideScale, Example.Decode, scaled);
        Example.Measure("DR128 inverse scaling", () => scaled.To128() / wideScale, Example.Decode, initial);

        Fraction large = Fraction.Scaled(1, 1, 900), third = new(1, 3);
        var operands = new[] { large.To128(), third.To128(), (-large).To128() };
        Example.Require(Example.Decode(DRNumber128.Sum(operands)) == third, "Wide-range exact cancellation.");
        Example.Measure("DR128 sequential", () => operands[0] + operands[1] + operands[2], Example.Decode, third);
        Example.Measure("DR128 exact sum", () => DRNumber128.Sum(operands), Example.Decode, third);
        var doubleOperands = new[] { large.ToDouble(), third.ToDouble(), (-large).ToDouble() };
        Example.Measure("Double Neumaier", () => Example.Neumaier(doubleOperands), Fraction.FromDouble, third);
    }
}
