using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using DRNumber;

if (JsonSerializer.IsReflectionEnabledByDefault)
    throw new InvalidOperationException("This sample requires reflection-free JSON.");

var third = DRNumber64.Parse("1/3");
var wide = DRNumber128.FromDRNumber64(third);
var narrow = DRNumber64.Add(third, DRNumber64.FromDecimal(0.5m), Rounding.BestFraction);
var binary = DRNumber128.Multiply(wide, DRNumber128.FromInt64(3), Rounding.Binary);
var encoded = JsonSerializer.Serialize(narrow, SampleJson.Default.DRNumber64);
var encodedWide = JsonSerializer.Serialize(binary, SampleJson.Default.DRNumber128);
if (narrow.AsFraction() != (5, 6) || binary != DRNumber128.One ||
    JsonSerializer.Deserialize(encoded, SampleJson.Default.DRNumber64).Bits != narrow.Bits ||
    JsonSerializer.Deserialize(encodedWide, SampleJson.Default.DRNumber128).Bits != binary.Bits ||
    JsonSerializer.Deserialize("""{"Bits":1}""", SampleJson.Default.DRNumber64).Bits != 1 ||
    JsonSerializer.Deserialize("""{"Bits":1}""", SampleJson.Default.DRNumber128).Bits != 1 ||
    JsonSerializer.Deserialize("0.1"u8, SampleJson.Default.DRNumber128).AsFraction() != (1, 10) ||
    JsonSerializer.Deserialize("\"\\u0031/3\""u8, SampleJson.Default.DRNumber64).AsFraction() != (1, 3) ||
    DRNumber128.FromBytes(binary.ToBytes()).Bits != binary.Bits)
    throw new InvalidOperationException("Native AOT round-trip failed.");

var sharedSum = DRNumber64.Add(third, DRNumber64.FromFraction(4, 3), Rounding.Binary);
var rationalProduct = DRNumber128.Multiply(wide, DRNumber128.FromFraction(3, 5), Rounding.BestFraction);
var mixedDivision = DRNumber128.Divide(DRNumber128.FromDouble(0.5), wide, Rounding.Binary);
if (sharedSum.AsFraction() != (5, 3) || rationalProduct.AsFraction() != (1, 5) ||
    mixedDivision.AsFraction() != (3, 2))
    throw new InvalidOperationException("Native AOT rational and mixed arithmetic mismatch.");

var power = BigInteger.One << 800;
var wideNarrowQuotient = DRNumber64.Divide(DRNumber64.FromBigInteger(power), DRNumber64.FromInt64(3), Rounding.BestFraction);
var divisor = (BigInteger.One << 110) - 1;
var wideBinaryQuotient = DRNumber128.Divide(DRNumber128.One, DRNumber128.FromBigInteger(divisor), Rounding.Binary);
if (wideNarrowQuotient.Bits != DRNumber64.FromFraction(power, 3).Bits ||
    wideBinaryQuotient.Bits != DRNumber128.FromFraction(1, divisor, Rounding.Binary).Bits)
    throw new InvalidOperationException("Native AOT division mismatch.");

var h = (BigInteger.One << 71) + 2;
var coefficient = (BigInteger.One << 40) + 1;
var boundaryLeft = DRNumber128.FromFraction((h << 40) + 1, BigInteger.One << 552);
var boundaryRight = DRNumber128.FromBigInteger(coefficient * h + 1);
var boundaryExpected = DRNumber128.FromFraction(BigInteger.One, coefficient << 512);
if (DRNumber128.Divide(boundaryLeft, boundaryRight, Rounding.BestFraction).Bits != boundaryExpected.Bits)
    throw new InvalidOperationException("Native AOT boundary search mismatch.");

if (!CheckGenericMath<DRNumber64>() || !CheckGenericMath<DRNumber128>())
    throw new InvalidOperationException("Native AOT Generic Math mismatch.");

DRNumber64[] xs = [DRNumber64.One, DRNumber64.FromInt64(3), DRNumber64.FromInt64(5)];
DRNumber64[] ys = [DRNumber64.FromInt64(7), DRNumber64.FromInt64(11), DRNumber64.FromInt64(15)];
var moments = new ExactMoments();
moments.AddRange(xs.AsSpan(0, 1), ys.AsSpan(0, 1));
var rest = new ExactMoments();
rest.AddRange(xs.AsSpan(1), ys.AsSpan(1));
moments.Merge(rest);
var summary = moments.Snapshot().ToStatistics64();
bool batchCorrect = DRNumber64.Sum(xs) == DRNumber64.FromInt64(9) &&
    DRNumber64.TryDotProductExact(xs, ys, out var dot) && dot == DRNumber64.FromInt64(115) &&
    summary.FitLine?.Slope == DRNumber64.FromInt64(2) &&
    summary.FitLine?.ValueAtFirstX == ys[0] &&
    DRNumber128.DotProduct([DRNumber128.One], [DRNumber128.One]) == DRNumber128.One;
if (!batchCorrect) throw new InvalidOperationException("Native AOT exact batch mismatch.");

var separated = DRNumber128.FromBigInteger(BigInteger.One << 900);
bool performancePaths = (separated + DRNumber128.Parse("1/3")).Bits == separated.Bits &&
    DRNumber128.Remainder(DRNumber128.FromBigInteger(BigInteger.One << 200), DRNumber128.FromInt64(7), Rounding.BestFraction) ==
        DRNumber128.FromInt64(4);
if (!performancePaths) throw new InvalidOperationException("Native AOT consolidated arithmetic mismatch.");

var parseLimits = new DRNumberParseLimits(32, 12, 12, 12, 20, 128, 20000);
if (DRNumber64.TryParseBounded("1/7"u8, parseLimits, Rounding.Binary, out var seventh) != DRNumberOperationStatus.Success ||
    seventh.AsFraction() != (1, 7) || DRNumber128.TryParseBounded("1e2000", parseLimits, Rounding.BestFraction, out _) != DRNumberOperationStatus.BudgetExceeded)
    throw new InvalidOperationException("Native AOT bounded parse mismatch.");
var controlled = new ControlledExactAccumulator(new(1, 64, 64, 128, 128));
if (controlled.TryAddRange(xs).Processed != 1 || controlled.TryToDRNumber128(Rounding.Binary, out var controlledResult) != DRNumberOperationStatus.Success ||
    controlledResult != DRNumber128.One) throw new InvalidOperationException("Native AOT controlled state mismatch.");

Console.WriteLine("PASS reflection-free JSON, arithmetic, binary wire, Generic Math, UTF-8 and exact batches");

static bool CheckGenericMath<T>() where T : INumber<T>, ISignedNumber<T>, IMinMaxValue<T>
{
    T dividend = T.Parse("-5/3"u8, null);
    T remainder = dividend % T.CreateChecked(0.75m);
    Span<byte> bytes = stackalloc byte[34];
    return remainder == T.Parse("-1/6"u8, null) && T.IsNegative(remainder) &&
        T.CreateSaturating(double.PositiveInfinity) == T.MaxValue &&
        int.CreateTruncating(dividend) == -1 && remainder.TryFormat(bytes, out var written, "R", null) &&
        T.Parse(bytes[..written], null) == remainder;
}

[JsonSerializable(typeof(DRNumber64))]
[JsonSerializable(typeof(DRNumber128))]
[JsonSerializable(typeof(ulong))]
[JsonSerializable(typeof(UInt128))]
internal sealed partial class SampleJson : JsonSerializerContext;
