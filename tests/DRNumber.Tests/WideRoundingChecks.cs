using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using DRNumber;

static class WideRoundingChecks
{
    private static readonly Layout Format = new(111, 16383, 58, 10);
    private const ulong Limit = (1UL << 58) - 1;

    internal static void Run(bool trace)
    {
        int count = 0;
        var file = Path.Combine(AppContext.BaseDirectory, "Fixtures", "wide-division.csv");
        foreach (var line in File.ReadLines(file))
        {
            string[] words = line.Split(',');
            var left = UInt128.Parse(words[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var right = UInt128.Parse(words[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            CheckDivision(left, right, ++count, trace);
            CheckDivision(left ^ Format.Sign, right, count, trace: false);
        }
        Require(count == 14, "boundary fixture count");

        // In units of the separate binary scale, n/d differs from
        // 2^40/(2^40+1) by 1/((2^40+1)*d). This makes the rational
        // win by a much smaller error than the adjacent binary word.
        UInt128 h = (UInt128.One << 71) + 2;
        UInt128 nearN = (h << 40) + 1;
        UInt128 nearD = ((UInt128.One << 40) + 1) * h + 1;
        CheckDivision(Normal(nearN, -552), Normal(nearD, 0), 15, trace: false);
        CheckDivision(Normal(nearD, 551) | Format.Sign, Normal(nearN, 0), 16, trace: false);

        // A rational on the denominator limit has no alias at the next
        // exponent. This makes the lower end of the window observable.
        UInt128 largestH = (UInt128.One << 54) - 2;
        UInt128 edgeN = (largestH << 58) - 1;
        UInt128 edgeD = Limit * largestH - 1;
        CheckDivision(Normal(edgeN, -568), Normal(edgeD, 0), 17, trace: false);

        static UInt128 Normal(UInt128 significand, int exponent) =>
            ((UInt128)(exponent + 16383) << 111) | (significand - (UInt128.One << 111));

        // Midpoint of 2^-512/65545 and its nearest binary word.
        // In the clamped exponent this is a 143-bit denominator.
        UInt128 tieN = UInt128.Parse("400000000000000000000000000007FB", NumberStyles.HexNumber);
        UInt128 tieD = UInt128.Parse("8004800000000000000000000000", NumberStyles.HexNumber);
        CheckKernel(tieN, tieD, -543, 143);

        CheckDistance(1, UInt128.MaxValue, 3, 5, 1);
        CheckDistance(1, 0, 1, 1, 1);
        CheckDistance(0, 1, UInt128.MaxValue, 4, 7);

        var random = new Random(0x41001);
        foreach (int width in new[] { 127, 128, 129, 191, 192, 193, 197, 198, 199, 255, 256, 257 })
        {
            for (int i = 0; i < 4; i++)
            {
                UInt128 n = RandomWord(random) >> 16 | (UInt128.One << 111) | 1;
                UInt128 d = RandomWord(random) >> 16 | (UInt128.One << 111) | 1;
                CheckKernel(n, d, Format.MaxRational + width - 112, width);
                CheckKernel(n, d, Format.MinRational - width + 112, width);
            }
        }

        // Exercise arbitrary quotients and normalization/correction around
        // limb boundaries using an exact division of the constructed word.
        foreach (int bits in new[] { 31, 32, 63, 64, 65, 95, 96, 97, 127, 128 })
        {
            var mask = UInt128.MaxValue >> (128 - bits);
            for (int i = 0; i < 128; i++)
            {
                UInt128 d = (RandomWord(random) & mask) | (UInt128.One << (bits - 1));
                UInt128 high = RandomWord(random) % d, low = RandomWord(random);
                BigInteger input = ((BigInteger)high << 128) | (BigInteger)low;
                BigInteger expected = BigInteger.DivRem(input, (BigInteger)d, out var rest);
                UInt128 actual = Wide128.DivRem256(high, low, d, out var remainder);
                Require(actual == (UInt128)expected && remainder == (UInt128)rest, $"wide DivRem/{bits}, {high:X}:{low:X}/{d:X}");
            }
        }
        Console.WriteLine("PASS 14 registered boundary pairs, three additional rational winners, a wide midpoint, 96 width transitions, 1,280 wide quotient/remainder cases");
    }

    private static void CheckDivision(UInt128 left, UInt128 right, int specimen, bool trace)
    {
        var (a, b) = DivisionChecks.Decode(left, Format);
        var (c, d) = DivisionChecks.Decode(right, Format);
        BigInteger n = a * d, denominator = b * c;
        if (denominator.Sign < 0)
            (n, denominator) = (-n, -denominator);
        UInt128 expected = Oracle.Nearest(n, denominator, Format);
        var (candidateN, candidateD) = DivisionChecks.Decode(expected, Format);
        bool exact = candidateN * denominator == n * candidateD;
        var x = DRNumber128.FromBits(left);
        var y = DRNumber128.FromBits(right);
        foreach (var policy in Enum.GetValues<Rounding>())
        {
            if (trace)
            {
                Console.Error.WriteLine($"CASE 128,{policy},wide-{specimen:D2},{left:X},{right:X}");
                AppContext.SetSwitch("DRNumber.ResearchTrace", true);
            }
            UInt128 actual = DRNumber128.Divide(x, y, policy).Bits;
            if (trace)
                AppContext.SetSwitch("DRNumber.ResearchTrace", false);
            var target = policy == Rounding.BestFraction || exact ? expected : Oracle.NearestBinary(n, denominator, Format);
            if (trace)
                Console.WriteLine($"128,{policy},{specimen},{target:X}");
            Require(actual == target, $"boundary {specimen}/{policy}, {left:X}/{right:X}, {actual:X} != {target:X}");
        }
        Require(DRNumber128.TryDivideExact(x, y, out var value) == exact && value.Bits == (exact ? expected : 0),
            $"boundary exact {specimen}, {left:X}/{right:X}");
    }

    private static void CheckKernel(UInt128 numerator, UInt128 denominator, int scale, int width)
    {
        int top = scale + BinaryQuotient.FloorLog(numerator, denominator);
        var word = BinaryQuotient.Round(numerator, denominator, scale, top, Format.Bias, Format.Fraction, out var error);
        var result = WideSearch.TryBestScaledQuotient(numerator, denominator, scale, top,
            error, Format.Fraction, Limit, Format.Field, Format.MinRational, Format.MaxRational);

        Require(result.Fits == (width <= 256 - Format.Field), $"wide admission {width}, scale {scale}");
        if (!result.Fits)
            return;

        if (result.N != 0)
        {
            word = Format.Mode | ((UInt128)(result.Exponent & 1023) << 116) |
                ((UInt128)result.N << 58) | result.D;
        }
        BigInteger n = (BigInteger)numerator << Math.Max(scale, 0);
        BigInteger d = (BigInteger)denominator << Math.Max(-scale, 0);
        UInt128 expected = Oracle.Nearest(n, d, Format);
        Require(word == expected, $"wide kernel {width}, {numerator:X}/{denominator:X} × 2^{scale}, {word:X} != {expected:X}");
    }

    private static void CheckDistance(UInt128 high, UInt128 low, UInt128 narrow, ulong leftWeight, ulong rightWeight)
    {
        BigInteger wide = ((BigInteger)high << 128) | (BigInteger)low;
        BigInteger expected = BigInteger.Abs(wide * leftWeight - (BigInteger)narrow * rightWeight);
        var (actualHigh, actualLow) = WideSearch.BoundaryDistance(high, low, narrow, leftWeight, rightWeight);
        BigInteger actual = ((BigInteger)actualHigh << 128) | (BigInteger)actualLow;
        Require(actual == expected, $"wide distance {high:X}:{low:X} * {leftWeight} vs {narrow:X} * {rightWeight}");
    }

    private static UInt128 RandomWord(Random random)
    {
        Span<byte> data = stackalloc byte[16];
        random.NextBytes(data);
        return BinaryPrimitives.ReadUInt128LittleEndian(data);
    }

    private static void Require(bool good, string description)
    {
        if (!good)
            throw new InvalidOperationException(description);
    }
}
