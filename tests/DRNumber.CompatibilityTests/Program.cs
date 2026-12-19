using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DRNumber;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
AppContext.SetSwitch("DRNumber.BigIntegerOnly", args.Contains("--baseline"));
var api = PublicApi();
var wire = WireContract();
var expected = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "public-contract.txt"))
    .ReplaceLineEndings("\n");
var transcript = api + $"WIRE {wire}\n";
if (args.Contains("--emit-full"))
{
    var current = transcript.Split('\n').ToHashSet(StringComparer.Ordinal);
    Require(expected.Split('\n').All(current.Contains), "Existing API or wire contract differs");
    Console.Write(transcript);
}
else
    Require(transcript == expected, "Public API or wire contract differs");
if (!args.Contains("--emit-full"))
    Console.WriteLine($"PASS API, layout and wire contract ({api.Count(c => c == '\n')} entries, {wire})");

static string PublicApi()
{
    const BindingFlags flags = BindingFlags.Public | BindingFlags.Static |
        BindingFlags.Instance | BindingFlags.DeclaredOnly;
    var assembly = typeof(DRNumber64).Assembly;
    var signatures = new List<string> { assembly.GetName().Name! };
    foreach (var type in assembly.GetExportedTypes())
    {
        signatures.Add($"type {type.FullName} : {type.BaseType}");
        signatures.AddRange(type.GetInterfaces().Select(i => $"{type.FullName} implements {i}"));
        signatures.AddRange(type.GetFields(flags).Select(f =>
            $"{type.FullName} field {f.FieldType} {f.Name}" + (f.IsLiteral ? $" = {f.GetRawConstantValue()}" : "")));
        signatures.AddRange(type.GetProperties(flags).Select(p => $"{type.FullName} property {p}"));
        signatures.AddRange(type.GetMethods(flags).Cast<MethodBase>().Concat(type.GetConstructors(flags)).Select(m =>
            $"{type.FullName} {(m.IsStatic ? "static" : "instance")} {m} (" +
            string.Join(", ", m.GetParameters().Select(p =>
                $"{p.Name}:{p.ParameterType}:{p.IsOut}:{(p.HasDefaultValue ? p.DefaultValue : "")}")) + ")"));
    }
    signatures.Sort(StringComparer.Ordinal);
    return string.Join('\n', signatures) + "\n";
}

static string WireContract()
{
    var transcript = new StringBuilder();
    CheckLayout<DRNumber64>(8);
    CheckLayout<DRNumber128>(16);
    Require(default(DRNumber64).Bits == 0 && default(DRNumber128).Bits == 0, "Default zero");

    Capture<DRNumber64>(transcript, DRNumber64.FromFraction, DRNumber64.TryFromFractionExact,
        DRNumber64.Add, DRNumber64.Subtract, DRNumber64.Multiply, DRNumber64.Divide,
        x => x.Bits, x => DRNumber64.FromBits((ulong)x), x => x.AsFraction(),
        x => x.ToBytes(), b => DRNumber64.FromBytes(b),
        () => DRNumber64.FromDouble(double.NaN), 1073, 1024, 28);
    Capture<DRNumber128>(transcript, DRNumber128.FromFraction, DRNumber128.TryFromFractionExact,
        DRNumber128.Add, DRNumber128.Subtract, DRNumber128.Multiply, DRNumber128.Divide,
        x => x.Bits, DRNumber128.FromBits, x => x.AsFraction(),
        x => x.ToBytes(), b => DRNumber128.FromBytes(b),
        () => DRNumber128.FromDouble(double.NaN), 16493, 16384, 58);

    Require(JsonSerializer.Deserialize<DRNumber64>("""{"bits":1}""",
        new JsonSerializerOptions { Converters = { new OffsetBitsConverter() } }).Bits == 2,
        "Legacy JSON honors custom numeric converter");
    var mutableOptions = new JsonSerializerOptions();
    var reader = new Utf8JsonReader("""{"Bits":1}"""u8);
    Require(reader.Read() &&
        new DRNumber64JsonConverter().Read(ref reader, typeof(DRNumber64), mutableOptions).Bits == 1 &&
        mutableOptions.IsReadOnly, "Direct legacy converter preserves resolver and freezes options");
    var otherReader = new Utf8JsonReader("""{"Bits":1}"""u8);
    var customOptions = new JsonSerializerOptions { Converters = { new OffsetBitsConverter() } };
    Require(otherReader.Read() &&
        new DRNumber64JsonConverter().Read(ref otherReader, typeof(DRNumber64), customOptions).Bits == 2,
        "Direct legacy converter honors custom numeric converter");
    return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(transcript.ToString())));
}

static void CheckLayout<T>(int bytes) where T : struct
{
    var fields = typeof(T).GetFields(BindingFlags.Instance | BindingFlags.NonPublic);
    Require(Unsafe.SizeOf<T>() == bytes && !RuntimeHelpers.IsReferenceOrContainsReferences<T>(),
        $"Stored size/reference layout for {typeof(T)}");
    Require(typeof(T).IsLayoutSequential && typeof(T).IsDefined(typeof(IsReadOnlyAttribute), false) &&
        fields.Length == 1 && fields[0].IsInitOnly &&
        fields[0].FieldType == (bytes == 8 ? typeof(ulong) : typeof(UInt128)) &&
        Marshal.OffsetOf<T>(fields[0].Name) == 0, $"Field layout for {typeof(T)}");
}

static void Capture<T>(StringBuilder output, Func<BigInteger, BigInteger, Rounding, T> make,
    TryFraction<T> exact, Func<T, T, Rounding, T> add, Func<T, T, Rounding, T> subtract,
    Func<T, T, Rounding, T> multiply, Func<T, T, Rounding, T> divide,
    Func<T, UInt128> bits, Func<UInt128, T> fromBits, Func<T, (BigInteger, BigInteger)> fraction,
    Func<T, byte[]> bytes, Func<byte[], T> fromBytes, Action nonFinite,
    int subnormalShift, int overflowShift, int field)
    where T : struct, ISpanParsable<T>, ISpanFormattable, IEquatable<T>, IComparable<T>
{
    var random = new Random(0x5D11);
    var cases = new List<(BigInteger N, BigInteger D)>
    {
        (0, 1), (-1, 7), (15, 32), (31, 29), (19, -11), (1, 1_000_000_007),
        ((BigInteger.One << 109) + 1, (BigInteger.One << 111) + 7),
        (1, BigInteger.One << subnormalShift), (-3, BigInteger.One << (subnormalShift + 1)),
        (1, BigInteger.One << (subnormalShift + 1)), (BigInteger.One << (overflowShift - 1), 1)
    };
    for (int i = 0; i < 256; i++)
        cases.Add((random.NextInt64(-4_000_000_000, 4_000_000_000), random.NextInt64(1, 4_000_000_000)));

    foreach (var policy in Enum.GetValues<Rounding>())
        foreach (var (n, d) in cases)
        {
            var a = make(n, d, policy);
            var b = make(7, 13, Rounding.BestFraction);
            var binary = bytes(a);
            string text = a.ToString("R", CultureInfo.InvariantCulture);
            string json = JsonSerializer.Serialize(a);
            string legacy = """{"Bits":""" + bits(a) + "}";
            Require(bits(fromBytes(binary)) == bits(a) && bits(T.Parse(text, null)) == bits(a) &&
                bits(JsonSerializer.Deserialize<T>(json)) == bits(a) &&
                bits(JsonSerializer.Deserialize<T>(legacy)) == bits(a), "Wire round-trip");
            var hasExact = exact(n, d, out var exactValue);
            output.Append(bits(a).ToString("X")).Append('|').Append(fraction(a)).Append('|')
                .Append(Convert.ToHexString(binary)).Append('|').Append(text).Append('|').Append(json).Append('|')
                .Append(hasExact).Append('|').Append(bits(exactValue)).Append('|').Append(Math.Sign(a.CompareTo(b)))
                .Append('|').Append(bits(add(a, b, policy))).Append('|').Append(bits(subtract(a, a, policy)))
                .Append('|').Append(bits(multiply(a, b, policy))).Append('|').Append(bits(divide(a, b, policy)))
                .Append('\n');
        }

    var one = make(1, 1, Rounding.BestFraction);
    var alternateOne = fromBits((UInt128.One << (field == 28 ? 63 : 127)) | (UInt128.One << (field + 1)) | 2);
    Require(one.Equals(alternateOne) && one.CompareTo(alternateOne) == 0 &&
        one.GetHashCode() == alternateOne.GetHashCode(), "Alternate encoding equality/hash");
    CaptureException(() => make(BigInteger.One << overflowShift, 1, Rounding.Binary));
    CaptureException(() => make(1, 0, Rounding.BestFraction));
    CaptureException(() => divide(one, default, Rounding.Binary));
    CaptureException(() => fromBytes([]));
    CaptureException(() => JsonSerializer.Deserialize<T>("""{"Bits":1,"bits":2}"""));
    CaptureException(nonFinite);

    void CaptureException(Action operation)
    {
        try { operation(); }
        catch (Exception e)
        {
            output.Append(e.GetType().FullName).Append('\n');
            return;
        }
        throw new InvalidOperationException("Expected exception");
    }
}

static void Require(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

delegate bool TryFraction<T>(BigInteger n, BigInteger d, out T value);

sealed class OffsetBitsConverter : JsonConverter<ulong>
{
    public override ulong Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetUInt64() + 1;

    public override void Write(Utf8JsonWriter writer, ulong value, JsonSerializerOptions options) =>
        writer.WriteNumberValue(value - 1);
}
