namespace DRNumber.Examples;

internal static class Finance
{
    internal static void Run()
    {
        // Synthetic invoice: 3 installments; each can only be settled in integer cents.
        // Keep the 1/3 quantity until the invoice total is calculated. Midpoints round to even.
        Fraction price = new(5, 100), quantity = new(1, 3);
        Fraction line = price * quantity;
        Fraction invoice = line * 3;
        Example.Require((line * 100).RoundInteger() * 3 == 6 &&
            (invoice * 100).RoundInteger() == 5, "Premature per-line settlement changes the total.");
        Console.WriteLine($"Exact line={line}; rounding three lines independently costs 6 cents; " +
            "invoice total is 5 cents; allocate 2, 2, 1 cents in input order.");
        Example.Measure("Double unsettled invoice", () => 0.05d * (1d / 3) * 3, Fraction.FromDouble, invoice);
        Example.Measure("Decimal unsettled invoice", () => 0.05m * (1m / 3) * 3, Fraction.FromDecimal, invoice);
        Example.Measure("Scaled integer cents", () => Allocate(5, 3), x => new(x.Sum(), 100), invoice);
        Example.Measure("DR64 unsettled invoice", () => price.To64() * quantity.To64() * DRNumber64.FromInt64(3),
            Example.Decode, invoice);
        Example.Measure("DR128 unsettled invoice", () => price.To128() * quantity.To128() * DRNumber128.FromInt64(3),
            Example.Decode, invoice);
        Example.Measure("Exact unsettled invoice", () => price * quantity * 3, Example.Identity, invoice);

        // Synthetic exchange and discount terms. Round only once, in the destination currency.
        Fraction subtotal = new(5985, 100), discount = new(1, 7), exchange = new(7, 6);
        Fraction foreign = subtotal * (1 - discount) * exchange;
        Example.Require(foreign == subtotal, "The synthetic discount and exchange factors cancel.");
        Example.Measure("Decimal discount and FX", () => 59.85m * (1m - 1m / 7) * (7m / 6),
            Fraction.FromDecimal, foreign);
        Example.Measure("DR64 discount and FX", () => subtotal.To64() * (DRNumber64.One - discount.To64()) * exchange.To64(),
            Example.Decode, foreign);
        Example.Measure("DR128 discount and FX", () => subtotal.To128() * (DRNumber128.One - discount.To128()) * exchange.To128(),
            Example.Decode, foreign);
    }

    private static long[] Allocate(long cents, int count)
    {
        long each = Math.DivRem(cents, count, out long remainder);
        return Enumerable.Range(0, count).Select(i => checked(each + (i < Math.Abs(remainder) ? Math.Sign(remainder) : 0))).ToArray();
    }
}
