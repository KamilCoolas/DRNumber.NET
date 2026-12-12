using System.Numerics;
using BenchmarkDotNet.Attributes;
using DRNumber;

// double rounds at every IEEE binary64 step. decimal uses its own base-ten
// rounding. ExactFraction returns the exact unbounded rational result.
[MemoryDiagnoser]
public class Competitive
{
    private double binaryPrice;
    private decimal decimalPrice;
    private BigInteger priceInCents;
    private int quantity;
    private int discountDenominator;

    [GlobalSetup]
    public void Setup()
    {
        binaryPrice = 19.95;
        decimalPrice = 19.95m;
        priceInCents = 1995;
        quantity = 3;
        discountDenominator = 7;

        if (Math.Abs(DoubleInvoice() - 51.3) > 1e-14 ||
            Math.Abs(DecimalInvoice() - 51.3m) > 0.0000000000000000000000001m ||
            ExactFractionInvoice() != (513, 10) || Dr128Invoice().AsFraction() != (513, 10))
            throw new InvalidOperationException("Competitive invoice validation.");
    }

    [Benchmark]
    public double DoubleInvoice()
    {
        var subtotal = binaryPrice * quantity;
        return subtotal - subtotal * (1d / discountDenominator);
    }

    [Benchmark]
    public decimal DecimalInvoice()
    {
        var subtotal = decimalPrice * quantity;
        return subtotal - subtotal * (1m / discountDenominator);
    }

    [Benchmark]
    public (BigInteger, BigInteger) ExactFractionInvoice()
    {
        var (subtotalN, subtotalD) = Reduce(priceInCents * quantity, 100);
        var (discountN, discountD) = Reduce(subtotalN, subtotalD * discountDenominator);
        return Reduce(subtotalN * discountD - discountN * subtotalD, subtotalD * discountD);
    }

    [Benchmark]
    public DRNumber128 Dr128Invoice()
    {
        var subtotal = DRNumber128.FromDecimal(decimalPrice) * DRNumber128.FromInt64(quantity);
        return subtotal - subtotal * DRNumber128.FromFraction(1, discountDenominator);
    }

    private static (BigInteger, BigInteger) Reduce(BigInteger n, BigInteger d)
    {
        BigInteger gcd = BigInteger.GreatestCommonDivisor(n, d);
        return (n / gcd, d / gcd);
    }
}
