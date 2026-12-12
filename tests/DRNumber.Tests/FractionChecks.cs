using System.Numerics;
using DRNumber;
using Rationals;

static class FractionChecks
{
    internal static void Run()
    {
        var sum = new ExactAccumulator();
        const int count = 1024;
        BigInteger shared = 1_000_000_007;
        int expected = 0;
        for (int i = 0; i < count; i++)
        {
            int numerator = i % 13 + 1;
            expected += numerator;
            sum.AddFraction(numerator, shared);
        }
        Check(!sum.IsWide, "a shared small denominator stays in fixed width");
        Check(sum.ToFraction() == (expected, shared), "shared small denominator sum");

        var large = (BigInteger.One << 211) + 15;
        sum.Clear();
        for (int i = 0; i < count; i++)
            sum.AddFraction(1, large);
        Check(sum.IsWide, "wide odd denominator");
        Check(sum.ToFraction() == (count, large), "shared wide denominator sum");
        sum.AddFraction(count, -large);
        Check(sum.IsZero && sum.ToFraction() == (0, 1), "wide cancellation");

        sum.Clear();
        sum.AddFraction(BigInteger.One << 300, -(BigInteger.One << 500));
        Check(!sum.IsWide && sum.ToFraction() == (-1, BigInteger.One << 200), "reduced wide dyadic term");
        sum.AddFraction(0, -large);
        Check(!sum.IsWide && sum.ToFraction() == (-1, BigInteger.One << 200), "zero term is a no-op");
        try
        {
            sum.AddFraction(0, 0);
            throw new InvalidOperationException("The fraction 0/0 must be rejected");
        }
        catch (DivideByZeroException) { }

        BigInteger[] denominators = [77, -143, large, large * 13, large * 11, BigInteger.One << 270];
        BigInteger[] numerators = [3, 5, -17, 7, BigInteger.One << 189, -1];
        Rational reference = new(-1, BigInteger.One << 200);
        for (int i = 0; i < denominators.Length; i++)
        {
            sum.AddFraction(numerators[i], denominators[i]);
            reference = (reference + new Rational(numerators[i], denominators[i])).CanonicalForm;
            Check(sum.ToFraction() == (reference.Numerator, reference.Denominator), "mixed fixed and wide terms");
        }

        // Check a transition back to adding a compact term after the wide fallback.
        sum.Add(DRNumber64.FromFraction(-1, 13));
        reference = (reference + new Rational(-1, 13)).CanonicalForm;
        Check(sum.ToFraction() == (reference.Numerator, reference.Denominator), "compact term in wide accumulator");
        Console.WriteLine("PASS AddFraction: shared denominators, fixed and wide paths, sign, zero and mixed additions");
    }

    static void Check(bool success, string detail)
    {
        if (!success) throw new InvalidOperationException($"AddFraction: {detail}");
    }
}
