namespace DRNumber.Examples;

internal static class Engineering
{
    internal static void Run()
    {
        // International inch = 127/5 mm. One US liquid gallon = 231 cubic inches.
        Fraction inches = new(7, 3), factor = new(127, 5);
        Fraction mm = inches * factor;
        Example.Require(mm == new Fraction(889, 15), "International inch definition.");
        Example.Measure("Exact reference (mm)", () => inches * factor, Example.Identity, mm);
        Example.Measure("Double (mm)", () => inches.ToDouble() * factor.ToDouble(), Fraction.FromDouble, mm);
        Example.Measure("Decimal (mm)", () => inches.ToDecimal() * factor.ToDecimal(), Fraction.FromDecimal, mm);
        Example.Measure("DR64 (mm)", () => inches.To64() * factor.To64(), Example.Decode, mm);
        Example.Measure("DR128 (mm)", () => inches.To128() * factor.To128(), Example.Decode, mm);

        Example.Measure("Rationals (mm)", () => ThirdParty.ToRational(inches) * ThirdParty.ToRational(factor), ThirdParty.Decode, mm);
        Example.Measure("ERational (mm)", () => ThirdParty.ToPeter(inches).Multiply(ThirdParty.ToPeter(factor)), ThirdParty.Decode, mm);
        Fraction drivingTeeth = 19, drivenTeeth = 73;
        Fraction outputRpm = 1450 * drivingTeeth / drivenTeeth;
        Example.Measure("DR64 gear output RPM", () => (1450 * drivingTeeth).To64() / drivenTeeth.To64(), Example.Decode, outputRpm);
        Example.Measure("DR128 gear output RPM", () => (1450 * drivingTeeth).To128() / drivenTeeth.To128(), Example.Decode, outputRpm);

        // A simulated measured decimal coefficient. Its digits specify the input, rather than sensor accuracy.
        const decimal reading = 12.345678901234567890123m;
        Fraction source = Fraction.FromDecimal(reading);
        Fraction stored = Example.Decode(DRNumber64.FromDecimal(reading));
        Fraction volumeFactor = 231 * factor * factor * factor;
        Fraction gallons = new(11, 7);
        Fraction litres = gallons * volumeFactor / 1_000_000;
        Example.Measure("Double gallon to litre", () => gallons.ToDouble() * 231 * Math.Pow(25.4, 3) / 1_000_000,
            Fraction.FromDouble, litres);
        Example.Measure("DR64 gallon to litre", () => gallons.To64() * (volumeFactor / 1_000_000).To64(), Example.Decode, litres);
        Example.Measure("DR128 gallon to litre", () => gallons.To128() * (volumeFactor / 1_000_000).To128(), Example.Decode, litres);
        Console.WriteLine($"DR64 measurement ingress error={Example.Compact((stored - source).Abs())}; " +
            $"gallon/mm³ exact ratio={volumeFactor}");
        Example.Measure("Decimal round trip ×16", () =>
        {
            decimal value = reading;
            for (int i = 0; i < 16; i++) value = value * 25.4m / 25.4m;
            return value;
        }, Fraction.FromDecimal, source);
        Example.Measure("DR64 round trip ×16", () =>
        {
            var value = DRNumber64.FromDecimal(reading);
            var unit = DRNumber64.FromFraction(127, 5);
            for (int i = 0; i < 16; i++) value = value * unit / unit;
            return value;
        }, Example.Decode, source, 32);
    }
}
