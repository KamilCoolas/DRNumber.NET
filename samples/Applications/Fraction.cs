using System.Globalization;
using System.Numerics;

namespace DRNumber.Examples;

// Independent of the DRNumber encoder. All operations return reduced fractions.
public readonly record struct Fraction : IComparable<Fraction>
{
    public BigInteger N { get; }
    public BigInteger D { get; }
    public static Fraction Zero => new(0, 1);
    public static Fraction One => new(1, 1);

    public Fraction(BigInteger n, BigInteger d)
    {
        if (d.IsZero) throw new DivideByZeroException("The denominator must be nonzero.");
        var gcd = BigInteger.GreatestCommonDivisor(n, d) * d.Sign;
        N = n / gcd;
        D = d / gcd;
    }

    public Fraction((BigInteger N, BigInteger D) pair) : this(pair.N, pair.D) { }

    public static Fraction Scaled(BigInteger n, BigInteger d, int exponent) =>
        exponent >= 0 ? new(n << exponent, d) : new(n, d << -exponent);

    public static Fraction FromDouble(double value)
    {
        if (!double.IsFinite(value)) throw new OverflowException("The binary64 value is nonfinite.");
        ulong bits = BitConverter.DoubleToUInt64Bits(value);
        int exponent = (int)((bits >> 52) & 2047);
        ulong coefficient = bits & ((1UL << 52) - 1);
        if (exponent != 0) coefficient |= 1UL << 52;
        return Scaled(BigInteger.CreateChecked(coefficient) * (bits >> 63 == 0 ? 1 : -1),
            1, Math.Max(1, exponent) - 1075);
    }

    public static Fraction FromDecimal(decimal value)
    {
        Span<int> fields = stackalloc int[4];
        decimal.GetBits(value, fields);
        BigInteger n = (uint)fields[0] | ((BigInteger)(uint)fields[1] << 32) | ((BigInteger)(uint)fields[2] << 64);
        return new(n * (fields[3] < 0 ? -1 : 1), BigInteger.Pow(10, (fields[3] >> 16) & 255));
    }

    // Round using the exact coefficient and midpoint-to-even rules.
    public BigInteger RoundInteger()
    {
        var whole = BigInteger.DivRem(BigInteger.Abs(N), D, out var remainder);
        int comparison = (2 * remainder).CompareTo(D);
        if (comparison > 0 || (comparison == 0 && !whole.IsEven)) whole++;
        return whole * N.Sign;
    }

    public double ToDouble()
    {
        if (N.IsZero) return 0;
        var magnitude = BigInteger.Abs(N);
        int exponent = checked((int)(magnitude.GetBitLength() - D.GetBitLength()));
        if ((exponent >= 0 ? magnitude.CompareTo(D << exponent) : (magnitude << -exponent).CompareTo(D)) < 0)
            exponent--;
        if (exponent > 1023) return N.Sign * double.PositiveInfinity;
        int scale = Math.Max(exponent - 52, -1074);
        BigInteger rounded = Scaled(N, D, -scale).RoundInteger();
        return rounded.IsZero && N.Sign < 0 ? -0.0 : Math.ScaleB((double)rounded, scale);
    }

    public decimal ToDecimal()
    {
        BigInteger max = (BigInteger.One << 96) - 1;
        if (BigInteger.Abs(N) > max * D) throw new OverflowException("The source exceeds Decimal's range.");
        for (int scale = 28; scale >= 0; scale--)
        {
            BigInteger n = BigInteger.Abs(new Fraction(N * BigInteger.Pow(10, scale), D).RoundInteger());
            if (n <= max)
                return new decimal((int)(uint)(n & uint.MaxValue), (int)(uint)((n >> 32) & uint.MaxValue),
                    (int)(uint)(n >> 64), N.Sign < 0, (byte)scale);
        }
        throw new OverflowException("The source exceeds Decimal's range.");
    }

    public DRNumber64 To64(Rounding policy = Rounding.BestFraction) => DRNumber64.FromFraction(N, D, policy);
    public DRNumber128 To128(Rounding policy = Rounding.BestFraction) => DRNumber128.FromFraction(N, D, policy);
    public Fraction Abs() => new(BigInteger.Abs(N), D);
    public int CompareTo(Fraction other) => (N * other.D).CompareTo(other.N * D);
    public override string ToString() => D.IsOne ? N.ToString(CultureInfo.InvariantCulture) :
        string.Create(CultureInfo.InvariantCulture, $"{N}/{D}");
    public static implicit operator Fraction(long value) => new(value, 1);
    public static Fraction operator -(Fraction x) => new(-x.N, x.D);
    public static Fraction operator +(Fraction x, Fraction y) => new(x.N * y.D + y.N * x.D, x.D * y.D);
    public static Fraction operator -(Fraction x, Fraction y) => x + -y;
    public static Fraction operator *(Fraction x, Fraction y) => new(x.N * y.N, x.D * y.D);
    public static Fraction operator /(Fraction x, Fraction y) => new(x.N * y.D, x.D * y.N);
    public static Fraction operator %(Fraction x, Fraction y) => new(x.N * y.D % (x.D * y.N), x.D * y.D);
}
