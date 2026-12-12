using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using DRNumber;

static class ApiChecks
{
    static int checks;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    internal static void Run()
    {
        TextChecks();
        ConversionChecks();
        SerializationChecks();
        Console.WriteLine($"PASS public API: {checks:N0} assertions for text, conversions, binary, JSON and generic contracts");
    }

    static void Is(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException($"API: {detail}");
        checks++;
    }

    static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { checks++; return; }
        throw new InvalidOperationException($"API: expected {typeof(T).Name}");
    }

    static U Twice<U>(ReadOnlySpan<char> s) where U : ISpanParsable<U>,
        IAdditionOperators<U,U,U>, IAdditiveIdentity<U,U>, IMultiplicativeIdentity<U,U>,
        IUnaryPlusOperators<U,U>, IUnaryNegationOperators<U,U>
    {
        U x = +U.Parse(s, Inv);
        return (U.AdditiveIdentity + x) + (U.MultiplicativeIdentity + -(-x));
    }

    static void TextChecks()
    {
        Is(Twice<DRNumber64>("1/3") == DRNumber64.FromFraction(5,3), "generic DRNumber64");
        Is(Twice<DRNumber128>("1/3") == DRNumber128.FromFraction(5,3), "generic DRNumber128");
        Is(DRNumber64.Parse("  -1,25e+1 ", Polish).AsFraction() == (-25,2), "Polish exponent");
        Is(DRNumber128.Parse("-.5E-1", Inv).AsFraction() == (-1,20), "leading decimal point");
        Is(DRNumber64.Parse("3 / -9", Inv).AsFraction() == (-1,3), "signed denominator");
        Is(DRNumber128.Parse("1.", Inv) == DRNumber128.One, "trailing decimal point");
        var custom = (NumberFormatInfo)Inv.NumberFormat.Clone();
        custom.NegativeSign = "minus"; custom.PositiveSign = "plus"; custom.NumberDecimalSeparator = "::";
        Is(DRNumber128.Parse("minus12::5eplus1", custom).AsFraction() == (-125,1), "multi-character culture tokens");
        Is(DRNumber128.FromFraction(-1,8).ToString("F2", Polish) == "-0,12", "fixed format midpoint");
        Is(DRNumber128.FromFraction(3,8).ToString("F2", Polish) == "0,38", "fixed format rounds to even");
        Is(DRNumber64.FromFraction(-1,1000).ToString("F2", Polish) == "0,00", "no negative decimal zero");
        var fixedPolish = (NumberFormatInfo)Polish.NumberFormat.Clone();
        fixedPolish.NumberDecimalDigits = 3;
        Is(DRNumber64.FromFraction(1,8).ToString("F", fixedPolish) == "0,125", "default precision from provider");
        Span<char> buffer = stackalloc char[64];
        Is(DRNumber64.One.TryFormat(buffer, out int chars, "R", Polish) &&
            buffer[..chars].SequenceEqual("0x1FF8000000000000"), "hex format vector");
        buffer.Fill('#');
        Is(!DRNumber128.One.TryFormat(buffer[..3], out chars, "R", Polish) && chars == 0 && buffer[0] == '#',
            "TryFormat small buffer");
        Throws<FormatException>(() => DRNumber64.One.ToString("X"));
        Throws<FormatException>(() => DRNumber128.One.ToString("F100"));
        Throws<ArgumentNullException>(() => DRNumber64.Parse((string)null!, Inv));
        foreach (string? invalid in new string?[] { null,"","   ","-","1//2","1/0","1e","1e-",".","3 4",
            "NaN","Infinity","-Infinity","0x1","0x8000000000000000","1\0","1/2\0","--1","1,000" })
        {
            Is(!DRNumber64.TryParse(invalid, Inv, out var a) && a.Bits==0, $"invalid narrow {invalid}");
            Is(!DRNumber128.TryParse(invalid, Inv, out var b) && b.Bits==0, $"invalid wide {invalid}");
        }
        Throws<FormatException>(() => DRNumber128.Parse("1/0", Inv));
        Throws<OverflowException>(() => DRNumber64.Parse("1e400", Inv));
        Throws<OverflowException>(() => DRNumber128.Parse("1e9999999999999999999", Inv));
        Is(!DRNumber128.TryParse("1e5001", Inv, out var w) && w.Bits==0, "wide text overflow");
        Is(DRNumber128.Parse("-1e-5001", Inv).Bits==0, "wide text underflow");
        Is(!DRNumber128.TryParseExact("-1e-5001", Inv, out w) && w.Bits==0, "exact text underflow");
        Is(DRNumber64.TryParseExact("-0e-5001", Inv, out var z) && z.Bits==0, "exact text zero");
        Is(DRNumber64.TryParseExact("0.1", Inv, out z) && z.AsFraction()==(1,10), "exact decimal text");
        Is(!DRNumber64.TryParseExact("1/1000000007", Inv, out z) && z.Bits==0, "reject inexact fraction");
        Is(DRNumber128.TryParseExact("1/1000000007", Inv, out w), "wider exact fraction");
        Is(DRNumber64.FromFraction(1,BigInteger.One<<1073).Bits==1, "64 minimum subnormal");
        Is(DRNumber64.FromFraction(-1,BigInteger.One<<1074).Bits==0, "64 underflow tie");
        Is(DRNumber128.FromFraction(1,BigInteger.One<<16493).Bits==1, "128 minimum subnormal");
        Is(DRNumber128.FromFraction(-1,BigInteger.One<<16494).Bits==0, "128 underflow tie");
        var max64=(BigInteger.One<<1024)-(BigInteger.One<<972);
        Is(DRNumber64.FromBigInteger(max64).ToBigInteger()==max64, "64 maximum finite");
        Throws<OverflowException>(()=>DRNumber64.FromBigInteger(max64+(BigInteger.One<<971)));
        var max128=(BigInteger.One<<16384)-(BigInteger.One<<16272);
        Is(DRNumber128.FromBigInteger(max128).ToBigInteger()==max128, "128 maximum finite");
        Throws<OverflowException>(()=>DRNumber128.FromBigInteger(max128+(BigInteger.One<<16271)));
    }

    static void ConversionChecks()
    {
        Is(((DRNumber64)0.1m).AsFraction()==(1,10), "decimal input exact");
        Is(((DRNumber128)0.1d).AsFraction()==(3602879701896397L,36028797018963968L), "binary input exact");
        Is(DRNumber128.TryFromDoubleExact(double.Epsilon, out var x) && x.ToDouble()==double.Epsilon, "double subnormal");
        Is(!DRNumber64.TryFromDoubleExact(double.Epsilon, out var narrow) && narrow.Bits==0, "double subnormal too small");
        Is(DRNumber64.TryFromDoubleExact(-0.0, out var zero) && zero.Bits==0, "canonical negative zero");
        Is(!DRNumber128.TryFromDoubleExact(double.NaN, out x) && x.Bits==0, "try rejects NaN");
        Throws<ArgumentOutOfRangeException>(() => DRNumber64.FromDouble(double.PositiveInfinity));
        Throws<ArgumentOutOfRangeException>(() => DRNumber128.FromSingle(float.NaN));
        Is(DRNumber128.TryFromDecimalExact(0.125m, out x) && x.TryToDecimalExact(out decimal m) && m==0.125m, "decimal exact");
        Is(!DRNumber64.FromFraction(1,3).TryToDecimalExact(out m) && m==0, "decimal inexact");
        var max = (BigInteger.One<<96)-1;
        Is(DRNumber128.FromBigInteger(max).ToDecimal() == decimal.MaxValue, "decimal maximum");
        Is(DRNumber128.FromFraction(10*max+3,100).ToDecimal() == new decimal(-1,-1,-1,false,1),
            "decimal finer grid boundary");
        Throws<OverflowException>(() => DRNumber128.FromBigInteger(max+1).ToDecimal());
        Is(DRNumber128.FromFraction(1,BigInteger.Pow(10,30)).ToDecimal()==0m, "decimal underflow");
        Is((int)(DRNumber128)42 == 42 && (ushort)(DRNumber64)(ushort)7 == 7, "concrete integer casts");
        Is((UInt128)(DRNumber128)((UInt128)1<<100) == ((UInt128)1<<100), "128-bit integer cast");
        Is((nint)(DRNumber64)(nint)(-7) == -7, "native integer cast");
        Throws<OverflowException>(() => _ = (byte)DRNumber64.FromInt64(256));
        Is(DRNumber128.FromInt64(long.MaxValue).ToInt64()==long.MaxValue, "signed integer maximum");
        Is(DRNumber128.FromUInt64(ulong.MaxValue).TryToUInt64Exact(out ulong u) && u==ulong.MaxValue, "unsigned integer maximum");
        Is(DRNumber64.FromFraction(-8,3).ToInt64()==-2, "truncation toward zero");
        Is(!DRNumber64.FromFraction(-8,3).TryToInt64Exact(out long l) && l==0, "integer exact failure");
        Throws<OverflowException>(() => DRNumber128.FromBigInteger((BigInteger)long.MaxValue+1).ToInt64());
        Throws<OverflowException>(() => DRNumber64.FromInt64(-1).ToUInt64());
        Is(((DRNumber128)DRNumber64.Parse("1/3",Inv)).AsFraction()==(1,3), "exact width expansion");
        Is(!DRNumber64.TryFromDRNumber128Exact(DRNumber128.Parse("1/1000000007",Inv),out _), "lossy narrowing detection");

        var scale = BigInteger.One<<80;
        var midpoint = scale+(BigInteger.One<<56);
        Is(DRNumber128.FromFraction(midpoint+1,scale).ToSingle()==MathF.BitIncrement(1f), "Single direct rounding above midpoint");
        Is(DRNumber128.FromFraction(midpoint-1,scale).ToSingle()==1f, "Single direct rounding below midpoint");
        Is(DRNumber64.FromFraction((1L<<24)+1,1L<<24).ToSingle()==1f, "Single ties-to-even");
        var halfMidpoint = scale+(BigInteger.One<<69);
        Is(BitConverter.HalfToUInt16Bits(DRNumber128.FromFraction(halfMidpoint+1,scale).ToHalf())==0x3c01,
            "Half direct rounding above midpoint");
        Is(BitConverter.HalfToUInt16Bits(DRNumber128.FromFraction(halfMidpoint-1,scale).ToHalf())==0x3c00,
            "Half direct rounding below midpoint");
        Is(BitConverter.HalfToUInt16Bits(DRNumber64.FromFraction(-1,1L<<25).ToHalf())==0x8000, "negative Half underflow");
        Is(DRNumber64.FromInt64(65520).ToHalf()==Half.PositiveInfinity, "Half overflow midpoint");
        Is(float.IsPositiveInfinity(DRNumber128.FromBigInteger(BigInteger.One<<128).ToSingle()), "Single infinity");
        Is(double.IsPositiveInfinity(DRNumber128.FromBigInteger(BigInteger.One<<1024).ToDouble()), "Double infinity");
        for (int i=0; i<=ushort.MaxValue; i++)
        {
            Half h=BitConverter.UInt16BitsToHalf((ushort)i);
            if(!Half.IsFinite(h)) continue;
            ushort expected=h==(Half)0 ? (ushort)0 : (ushort)i;
            Is(BitConverter.HalfToUInt16Bits(DRNumber64.FromHalf(h).ToHalf())==expected, "all finite Half via 64");
            Is(BitConverter.HalfToUInt16Bits(DRNumber128.FromHalf(h).ToHalf())==expected, "all finite Half via 128");
        }
        var rng=new Random(12012);
        for (int i=0;i<8192;i++)
        {
            uint bits=(uint)rng.NextInt64(1L<<32);
            float value=BitConverter.UInt32BitsToSingle(bits);
            if (!float.IsFinite(value)) continue;
            uint expected=value==0f ? 0u : bits;
            Is(BitConverter.SingleToUInt32Bits(DRNumber64.FromSingle(value).ToSingle())==expected, "Single via 64");
            Is(BitConverter.SingleToUInt32Bits(DRNumber128.FromSingle(value).ToSingle())==expected, "Single via 128");
        }
    }

    static void SerializationChecks()
    {
        Span<byte> bytes = stackalloc byte[20];
        bytes.Fill(0x55);
        Is(!DRNumber64.One.TryWriteBytes(bytes[..7]) && bytes[0]==0x55, "short byte write");
        Is(DRNumber64.One.TryWriteBytes(bytes) && bytes[8]==0x55 &&
            Convert.ToHexString(bytes[..8])=="1FF8000000000000", "big endian 64 vector");
        Is(DRNumber128.One.TryWriteBytes(bytes) && bytes[16]==0x55 &&
            Convert.ToHexString(bytes[..16])=="1FFF8000000000000000000000000000", "big endian 128 vector");
        Is(!DRNumber128.TryReadBytes(bytes, out var x) && x.Bits==0, "strict binary length");
        BinaryPrimitives.WriteUInt64BigEndian(bytes, 1UL<<63);
        Is(!DRNumber64.TryReadBytes(bytes[..8],out _), "reserved rational denominator");
        BinaryPrimitives.WriteUInt64BigEndian(bytes, 1UL<<62);
        Is(DRNumber64.TryReadBytes(bytes[..8],out var z) && z.Bits==0, "signed zero byte normalization");
        BinaryPrimitives.WriteUInt128BigEndian(bytes, (UInt128)32767<<111);
        Is(!DRNumber128.TryReadBytes(bytes[..16],out _), "reserved 128 binary exponent");
        Throws<ArgumentException>(()=>DRNumber128.FromBytes(new byte[15]));
        Is(JsonSerializer.Serialize(DRNumber64.One)=="\"0x1FF8000000000000\"", "JSON hex vector");
        Is(JsonSerializer.Deserialize<DRNumber64>("0.1").AsFraction()==(1,10), "JSON decimal lexeme");
        Is(JsonSerializer.Deserialize<DRNumber128>("\"1/3\"").AsFraction()==(1,3), "JSON fraction string");
        string legacy=JsonSerializer.Serialize(new{DRNumber128.One.Bits,DRNumber128.One.IsRational},
            new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase});
        Is(JsonSerializer.Deserialize<DRNumber128>(legacy).Bits==DRNumber128.One.Bits, "legacy JSON");
        Throws<JsonException>(()=>JsonSerializer.Deserialize<DRNumber64>("{\"Bits\":0,\"bits\":1}"));
        Throws<JsonException>(()=>JsonSerializer.Deserialize<DRNumber64>("null"));
        Throws<JsonException>(()=>JsonSerializer.Deserialize<DRNumber64>("1e8000"));
        Throws<JsonException>(()=>JsonSerializer.Deserialize<DRNumber128>("[]"));
        var dict=new Dictionary<DRNumber128,int>{{DRNumber128.FromFraction(1,3),42}};
        Is(JsonSerializer.Deserialize<Dictionary<DRNumber128,int>>(JsonSerializer.Serialize(dict))![dict.Keys.Single()]==42,
            "JSON property roundtrip");
        var head=new Chunk("0."u8.ToArray());
        var tail=head.Append("125"u8.ToArray());
        var reader=new Utf8JsonReader(new ReadOnlySequence<byte>(head,0,tail,tail.Memory.Length), true, default);
        Is(reader.Read() && reader.HasValueSequence &&
            new DRNumber128JsonConverter().Read(ref reader,typeof(DRNumber128),new()).AsFraction()==(1,8), "multipart JSON token");

        var rng=new Random(12012);
        Span<byte> raw=stackalloc byte[16];
        for(int i=0;i<2048;i++)
        {
            rng.NextBytes(raw);
            if(DRNumber64.TryReadBytes(raw[..8],out var a))
            {
                Is(DRNumber64.Parse(a.ToString("R",Polish),Inv).Bits==a.Bits, "64 raw text roundtrip");
                Is(DRNumber64.Parse(a.ToString("G",Inv),Inv)==a, "64 general text roundtrip");
                Is(JsonSerializer.Deserialize<DRNumber64>(JsonSerializer.Serialize(a)).Bits==a.Bits, "64 JSON roundtrip");
            }
            if(DRNumber128.TryReadBytes(raw,out var b))
            {
                Is(DRNumber128.Parse(b.ToString("R",Polish),Inv).Bits==b.Bits, "128 raw text roundtrip");
                Is(DRNumber128.Parse(b.ToString("G",Inv),Inv)==b, "128 general text roundtrip");
                Is(JsonSerializer.Deserialize<DRNumber128>(JsonSerializer.Serialize(b)).Bits==b.Bits, "128 JSON roundtrip");
            }
        }
    }

    sealed class Chunk : ReadOnlySequenceSegment<byte>
    {
        internal Chunk(ReadOnlyMemory<byte> data) => Memory=data;
        internal Chunk Append(ReadOnlyMemory<byte> data)
        {
            var next=new Chunk(data){RunningIndex=RunningIndex+Memory.Length};
            Next=next;
            return next;
        }
    }
}
