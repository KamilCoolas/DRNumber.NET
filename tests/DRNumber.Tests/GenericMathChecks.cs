using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using DRNumber;

static class GenericMathChecks
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static int checks;

    internal static void Run()
    {
        CheckWidth(new Layout(51, 1023, 28, 6), DRNumber64.FromFraction,
            bits => DRNumber64.FromBits((ulong)bits), x => x.Bits, x => x.AsFraction(), DRNumber64.Remainder);
        CheckWidth(new Layout(111, 16383, 58, 10), DRNumber128.FromFraction,
            DRNumber128.FromBits, x => x.Bits, x => x.AsFraction(), DRNumber128.Remainder);

        var narrow = DRNumber64.FromFraction(-17, 23);
        var wide = DRNumber128.FromFraction(-17, 23);
        Is(ConvertChecked<DRNumber128, DRNumber64>(narrow).Bits == wide.Bits, "widening exact fraction");
        Is(ConvertTruncating<DRNumber128, DRNumber64>(narrow).Bits == wide.Bits, "widening truncating fraction");
        Is(ConvertChecked<DRNumber64, DRNumber128>(wide).Bits == narrow.Bits, "narrowing exact fraction");

        var threshold = (BigInteger.One << 1024) - (BigInteger.One << 972);
        var justOutside = DRNumber128.FromBigInteger(threshold + (BigInteger.One << 971));
        Throws<OverflowException>(() => ConvertChecked<DRNumber64, DRNumber128>(justOutside), "wide input overflow");
        Is(ConvertSaturating<DRNumber64, DRNumber128>(justOutside) == DRNumber64.MaxValue, "wide input clamp");
        Is(ConvertTruncating<DRNumber64, DRNumber128>(-justOutside) == DRNumber64.MinValue, "negative wide truncating clamp");
        Is(ConvertChecked<DRNumber64, DRNumber128>(DRNumber128.FromBits(1)).IsZero, "wide to narrow underflow");
        var inexactWide = DRNumber128.FromFraction(1, 1_000_000_007);
        var (n, d) = inexactWide.AsFraction();
        Is(ConvertChecked<DRNumber64, DRNumber128>(inexactWide).Bits ==
            Oracle.Nearest(n, d, new Layout(51, 1023, 28, 6)), "wide inexact rounding");
        Is(double.IsPositiveInfinity(ConvertChecked<double, DRNumber128>(DRNumber128.MaxValue)),
            "wide to double follows IEEE infinity");
        Is(double.IsNegativeInfinity(ConvertTruncating<double, DRNumber128>(DRNumber128.MinValue)),
            "negative wide to double follows IEEE infinity");
        Is(DRNumber64.TryParseExact("0.125"u8, out var exact64) && exact64.AsFraction() == (1, 8) &&
            !DRNumber64.TryParseExact("1/1000000007"u8, Inv, out _), "narrow UTF-8 exact surface");
        Is(DRNumber128.TryParseExact("1/1000000007"u8, out var exact128) && exact128.AsFraction() == (1, 1_000_000_007) &&
            !DRNumber128.TryParseExact(new byte[] { 0x31, 0xff }, Inv, out _), "wide UTF-8 exact surface");
        Is(DRNumber64.TryParse("0.125"u8, out exact64) && DRNumber128.TryParse("0.125"u8, out exact128) &&
            exact64.AsFraction() == exact128.AsFraction(), "UTF-8 convenience overloads");
        Console.WriteLine($"PASS Generic Math: {checks:N0} assertions through constraints across both widths");
    }

    static void CheckWidth<T>(Layout layout, Func<BigInteger, BigInteger, T> make,
        Func<UInt128, T> fromBits, Func<T, UInt128> bits, Func<T, (BigInteger N, BigInteger D)> fraction,
        Func<T, T, Rounding, T> remainder)
        where T : struct, INumber<T>, ISignedNumber<T>, IMinMaxValue<T>
    {
        T zero = T.Zero, one = T.One, three = T.CreateChecked(3);
        T half = make(1, 2), third = make(1, 3), almostThree = make(299, 100);
        T alias = fromBits(layout.Mode | ((UInt128)2 << layout.Field) | 2);
        T subnormal = fromBits(1), normal = fromBits(UInt128.One << layout.Fraction);
        Is(T.Radix == 2 && T.NegativeOne == -one && bits(T.MaxValue) == layout.MaxBinary &&
            bits(T.MinValue) == (layout.MaxBinary | layout.Sign), "radix and finite bounds");
        Is(T.AdditiveIdentity == zero && T.MultiplicativeIdentity == one && bits(+alias) == bits(alias),
            "identities and unary plus");
        Is(T.IsCanonical(three) && T.IsCanonical(third) && T.IsCanonical(subnormal) &&
            !T.IsCanonical(alias) && T.IsCanonical(zero), "canonical binary and rational");
        Is(T.IsNormal(third) && T.IsNormal(normal) && T.IsSubnormal(subnormal) && T.IsSubnormal(-subnormal) &&
            !T.IsNormal(subnormal) && !T.IsSubnormal(zero) && !T.IsNormal(zero), "normal and subnormal");
        foreach (T value in new[] { zero, one, third, alias, -subnormal, T.MinValue, T.MaxValue })
            Is(T.IsFinite(value) && T.IsRealNumber(value) && !T.IsComplexNumber(value) &&
                !T.IsImaginaryNumber(value) && !T.IsNaN(value) && !T.IsInfinity(value) &&
                !T.IsPositiveInfinity(value) && !T.IsNegativeInfinity(value), "finite real classifications");
        Is(T.IsZero(zero) && T.IsPositive(zero) && !T.IsNegative(zero) && T.IsNegative(-half) &&
            T.Sign(-half) == -1 && T.Sign(zero) == 0 && T.Sign(one) == 1, "generic sign and zero");
        Is(T.IsInteger(alias) && T.IsOddInteger(alias) && T.IsOddInteger(-three) &&
            T.IsInteger(T.MaxValue) && T.IsEvenInteger(T.MaxValue) &&
            T.IsEvenInteger(zero) && !T.IsOddInteger(zero) && !T.IsEvenInteger(third) &&
            !T.IsOddInteger(third) && !T.IsInteger(third) && !T.IsInteger(subnormal), "integer and parity");
        var evenRationalAlias = fromBits(layout.Mode | ((UInt128)12 << layout.Field) | 3);
        Is(T.IsEvenInteger(evenRationalAlias) && !T.IsOddInteger(evenRationalAlias), "scaled rational parity");
        Is(bits(T.Max(alias, one)) == bits(alias) && bits(T.MinNumber(alias, one)) == bits(alias) &&
            bits(T.MaxNumber(alias, one)) == bits(alias) && bits(T.Min(alias, one)) == bits(alias) &&
            bits(T.MaxMagnitude(-alias, -one)) == bits(-alias) &&
            bits(T.MinMagnitude(alias, one)) == bits(alias), "left raw alias tie");
        Is(T.MaxMagnitude(-one, one) == one && T.MinMagnitude(one, -one) == -one &&
            T.MaxMagnitudeNumber(one, -one) == one && T.MinMagnitudeNumber(-one, one) == -one &&
            T.MaxMagnitude(half, -one) == -one && T.MinMagnitude(-one, half) == half, "magnitude order");
        Is(T.Abs(-third) == third && bits(T.CopySign(alias, -one)) == bits(-alias) &&
            bits(T.CopySign(zero, -one)) == 0 && bits(T.CopySign(-alias, zero)) == bits(alias), "copy sign");
        Is(T.Clamp(three, -one, one) == one && T.Clamp(-three, -one, one) == -one &&
            bits(T.Clamp(alias, -one, one)) == bits(alias), "clamp");
        Throws<ArgumentException>(() => T.Clamp(zero, one, -one), "inverted clamp");
        Is(three.CompareTo((object?)null) > 0 && three.CompareTo((object)one) > 0, "object comparison");
        Throws<ArgumentException>(() => three.CompareTo("3"), "invalid object comparison");
        T increment = half, decrement = half;
        Is(increment++ == half && fraction(increment) == (3, 2) &&
            --decrement == -half && decrement == -half, "increment and decrement");

        Is(bits(T.CreateChecked(alias)) == bits(alias) && bits(T.CreateSaturating(alias)) == bits(alias) &&
            bits(T.CreateTruncating(alias)) == bits(alias), "same-type raw alias");
        Is(T.CreateChecked((sbyte)-2) == -one - one && T.CreateChecked((byte)3) == three &&
            T.CreateChecked((short)3) == three && T.CreateChecked((ushort)3) == three &&
            T.CreateChecked((char)3) == three && T.CreateChecked(3U) == three &&
            T.CreateChecked(3L) == three && T.CreateChecked(3UL) == three &&
            T.CreateChecked((nint)3) == three && T.CreateChecked((nuint)3) == three &&
            T.CreateChecked((UInt128)3) == three && T.CreateChecked((Int128)3) == three, "all integer inputs");
        Is(fraction(T.CreateChecked(Int128.MinValue)).N == (BigInteger)Int128.MinValue &&
            fraction(T.CreateChecked(UInt128.MaxValue)).N == (BigInteger.One << 128), "128-bit integer limits and rounding");
        Is(T.CreateChecked((Half)0.5) == half && T.CreateChecked(0.5f) == half &&
            T.CreateChecked(new NFloat(0.5)) == half, "binary floating input widths");
        Is(fraction(T.CreateChecked(0.1m)) == (1, 10) && fraction(T.CreateTruncating(0.1m)) == (1, 10),
            "decimal input exact with all modes");
        Is(bits(T.CreateChecked(0.1d)) == Oracle.Nearest(3602879701896397L, 36028797018963968L, layout),
            "independent binary input rounding");
        Throws<OverflowException>(() => T.CreateChecked(double.NaN), "checked NaN");
        Throws<OverflowException>(() => T.CreateChecked(float.NegativeInfinity), "checked negative infinity");
        Is(T.CreateSaturating(Half.NaN) == zero && T.CreateTruncating(double.NaN) == zero &&
            T.CreateSaturating(float.PositiveInfinity) == T.MaxValue &&
            T.CreateTruncating(double.NegativeInfinity) == T.MinValue, "nonfinite conversion policies");
        BigInteger limit = (BigInteger.One << (layout.Bias + 1)) - (BigInteger.One << (layout.Bias - layout.Fraction));
        Is(T.CreateChecked(limit) == T.MaxValue && T.CreateChecked(-limit) == T.MinValue, "exact ingress at bounds");
        Throws<OverflowException>(() => T.CreateChecked(limit + 1), "strict upper ingress bound");
        Is(T.CreateSaturating(limit + 1) == T.MaxValue && T.CreateTruncating(-limit - 1) == T.MinValue,
            "nonchecked out-of-range big integers");
        Throws<NotSupportedException>(() => T.CreateChecked(Complex.ImaginaryOne), "unsupported complex source");

        Is(sbyte.CreateChecked(-almostThree) == -2 && byte.CreateChecked(almostThree) == 2 &&
            short.CreateChecked(-almostThree) == -2 && ushort.CreateChecked(almostThree) == 2 &&
            ConvertChecked<char, T>(almostThree) == (char)2 && int.CreateChecked(-almostThree) == -2 &&
            uint.CreateChecked(almostThree) == 2 && long.CreateChecked(-almostThree) == -2 &&
            ulong.CreateChecked(almostThree) == 2 && nint.CreateChecked(-almostThree) == -2 &&
            nuint.CreateChecked(almostThree) == 2 && Int128.CreateChecked(-almostThree) == -2 &&
            UInt128.CreateChecked(almostThree) == 2 && BigInteger.CreateChecked(-almostThree) == -2,
            "all integer outputs truncate the exact quotient");
        Is(byte.CreateChecked(-half) == 0 && byte.CreateChecked(make(2559, 10)) == 255, "range after integer truncation");
        Throws<OverflowException>(() => byte.CreateChecked(-one), "checked unsigned overflow");
        Is(byte.CreateSaturating(-one) == 0 && byte.CreateTruncating(make(38475, 100)) == 255 &&
            int.CreateTruncating(T.MinValue) == int.MinValue && UInt128.CreateSaturating(T.MaxValue) == UInt128.MaxValue &&
            BigInteger.CreateTruncating(T.MaxValue) == limit, "bounded integer clamp and unbounded destination");
        Is(decimal.CreateChecked(half) == 0.5m && decimal.CreateChecked(third) == 0.3333333333333333333333333333m &&
            decimal.CreateTruncating(T.MinValue) == decimal.MinValue &&
            decimal.CreateSaturating(T.MaxValue) == decimal.MaxValue, "decimal output");
        Throws<OverflowException>(() => decimal.CreateChecked(T.MaxValue), "checked decimal overflow");
        Is(double.CreateChecked(third) == 1d / 3 && float.CreateTruncating(third) == 1f / 3 &&
            Half.CreateChecked(half) == (Half)0.5 && NFloat.CreateChecked(half).Value == 0.5 &&
            Half.IsPositiveInfinity(Half.CreateSaturating(T.MaxValue)), "IEEE output policies");
        Is(BitConverter.DoubleToUInt64Bits(double.CreateChecked(-subnormal)) ==
            (layout.Fraction == 51 ? 0x8000000000000002UL : 1UL << 63), "signed IEEE underflow/subnormal");
        Throws<NotSupportedException>(() => Complex.CreateChecked(half), "unsupported complex destination");

        Text<T>(bits, alias);
        Throws<DivideByZeroException>(() => _ = one % zero, "zero remainder divisor");
        Throws<DivideByZeroException>(() => _ = zero % zero, "zero remainder zero");
        Is(bits(zero % third) == 0 && bits((-three) % one) == 0, "canonical zero remainder");
        var random = new Random(0xD606);
        int inexact = 0;
        for (int i = 0; i < 180; i++)
        {
            long bound = 1L << (layout.Field - 1);
            T a = i % 9 == 0 ? T.MaxValue : i % 10 == 0 ? subnormal :
                make(random.NextInt64(1, bound), random.NextInt64(1, bound));
            T b = i % 11 == 0 ? normal : make(random.NextInt64(1, bound), random.NextInt64(1, bound));
            if ((i & 1) != 0) a = -a;
            if ((i & 2) != 0) b = -b;
            var (an, ad) = fraction(a);
            var (bn, bd) = fraction(b);
            BigInteger quotient = (an * bd) / (ad * bn);
            BigInteger numerator = an * bd - quotient * bn * ad, denominator = ad * bd;
            UInt128 expected = Oracle.Nearest(numerator, denominator, layout);
            var (nearestN, nearestD) = fraction(fromBits(expected));
            bool exact = nearestN * denominator == numerator * nearestD;
            if (!exact) inexact++;
            T best = a % b, binary = remainder(a, b, Rounding.Binary);
            Is(best == fromBits(expected) && bits(best) == bits(remainder(a, b, Rounding.BestFraction)) &&
                T.IsCanonical(best), "independent exact quotient and nearest remainder");
            Is(binary == fromBits(exact ? expected : Oracle.NearestBinary(numerator, denominator, layout)) &&
                T.IsCanonical(binary), "binary exact-first remainder");
        }
        Is(inexact >= 20, "remainder corpus includes inexact encodings");
    }

    static void Text<T>(Func<T, UInt128> bits, T alias) where T : INumber<T>
    {
        var info = (NumberFormatInfo)Inv.NumberFormat.Clone();
        info.NegativeSign = "−";
        info.PositiveSign = "⊕";
        info.NumberDecimalSeparator = "·";
        info.NumberGroupSeparator = " ";
        const NumberStyles grouped = NumberStyles.Float | NumberStyles.AllowThousands;
        const string text = "  −1 234·5e⊕1  ";
        T expected = T.CreateChecked(-12345);
        Is(T.Parse(text, grouped, info) == expected && T.Parse(text.AsSpan(), grouped, info) == expected &&
            T.Parse(Encoding.UTF8.GetBytes(text), grouped, info) == expected, "style parse all surfaces");
        Is(T.TryParse(text, grouped, info, out var fromString) && fromString == expected &&
            T.TryParse(text.AsSpan(), grouped, info, out var fromChars) && fromChars == expected &&
            T.TryParse(Encoding.UTF8.GetBytes(text), grouped, info, out var fromBytes) && fromBytes == expected,
            "style try-parse all surfaces");
        Is(T.Parse("12·5−", NumberStyles.Number, info) == T.CreateChecked(-12.5m), "trailing culture sign");
        Is(T.Parse("5e−1"u8, NumberStyles.AllowExponent, info) == T.CreateChecked(0.5m), "exponent sign without mantissa sign");
        Is(T.Parse(" 1/3 "u8, Inv) == T.One / T.CreateChecked(3), "legacy UTF-8 rational text");
        Is(T.TryParse("0.125"u8, Inv, out var parsed) && parsed == T.CreateChecked(0.125m), "default UTF-8 try parse");
        foreach (string invalid in new[] { " 1", "1 ", "-1", "1.0", "1e2", "1/2", "0x12", "1\0" })
            Is(!T.TryParse(invalid, NumberStyles.None, Inv, out var result) && result == T.Zero, "styles reject disallowed tokens");
        Throws<ArgumentException>(() => T.TryParse("1", NumberStyles.HexNumber, Inv, out _), "hex style disabled");
        Throws<ArgumentException>(() => T.Parse("1"u8, NumberStyles.AllowBinarySpecifier, Inv), "binary style disabled");
        Throws<ArgumentException>(() => T.Parse("1", NumberStyles.Currency, Inv), "currency style disabled");
        Throws<FormatException>(() => T.Parse(new byte[] { 0xc0, 0xb1 }, Inv), "overlong UTF-8");
        Is(!T.TryParse(new byte[] { 0x31, 0xff }, NumberStyles.None, Inv, out var malformed) &&
            malformed == T.Zero, "malformed styled UTF-8");
        Throws<FormatException>(() => T.Parse("1/0"u8, Inv), "invalid UTF-8 rational");
        Throws<OverflowException>(() => T.Parse("1e5010"u8, NumberStyles.Float, Inv), "styled overflow");
        Is(!T.TryParse("1e5010"u8, NumberStyles.Float, Inv, out var overflow) && overflow == T.Zero, "styled TryParse overflow");
        string longText = "1" + new string('0', 180) + "e-180";
        Is(T.Parse(Encoding.UTF8.GetBytes(longText), NumberStyles.Float, Inv) == T.One, "long UTF-8 coefficient");

        Span<byte> buffer = stackalloc byte[128];
        foreach (var (value, format) in new[] { (alias, "R"), (T.CreateChecked(-0.125m), "F3"), (T.One / T.CreateChecked(3), "G") })
        {
            byte[] expectedBytes = Encoding.UTF8.GetBytes(value.ToString(format, info));
            buffer.Fill(0x5a);
            Is(value.TryFormat(buffer[..expectedBytes.Length], out int length, format, info) &&
                buffer[..length].SequenceEqual(expectedBytes) && buffer[length] == 0x5a, "UTF-8 exact-sized format");
            if (format == "R")
                Is(bits(T.Parse(buffer[..length], info)) == bits(alias), "UTF-8 raw alias round trip");
            buffer.Fill(0x5a);
            Is(!value.TryFormat(buffer[..(expectedBytes.Length - 1)], out length, format, info) &&
                length == 0 && buffer.IndexOfAnyExcept((byte)0x5a) < 0, "UTF-8 short span is untouched");
        }
    }

    static T ConvertChecked<T, U>(U input) where T : INumberBase<T> where U : INumberBase<U> => T.CreateChecked(input);
    static T ConvertSaturating<T, U>(U input) where T : INumberBase<T> where U : INumberBase<U> => T.CreateSaturating(input);
    static T ConvertTruncating<T, U>(U input) where T : INumberBase<T> where U : INumberBase<U> => T.CreateTruncating(input);

    static void Is(bool success, string detail)
    {
        if (!success) throw new InvalidOperationException($"Generic Math: {detail}");
        checks++;
    }

    static void Throws<T>(Action action, string detail) where T : Exception
    {
        try { action(); }
        catch (T) { checks++; return; }
        throw new InvalidOperationException($"Generic Math: expected {typeof(T).Name} for {detail}");
    }
}
