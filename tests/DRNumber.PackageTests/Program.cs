using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using DRNumber;

var a = DRNumber64.FromFraction(-1, 3);
var b = DRNumber128.FromFraction(7, 13);
Check(typeof(DRNumber64).Assembly.GetName().Name == "DRNumber", "assembly identity");
Check(Unsafe.SizeOf<DRNumber64>() == 8 && Unsafe.SizeOf<DRNumber128>() == 16, "stored sizes");
Check(Convert.ToHexString(a.ToBytes()) == "E580000000000003", "64-bit wire vector");
Check(Convert.ToHexString(b.ToBytes()) == "BC9E000000000000000000000000000D", "128-bit wire vector");
Check(DRNumber64.FromBytes(a.ToBytes()).Bits == a.Bits, "64-bit bytes");
Check(DRNumber128.FromBytes(b.ToBytes()).Bits == b.Bits, "128-bit bytes");
Check(JsonSerializer.Deserialize<DRNumber64>(JsonSerializer.Serialize(a)).Bits == a.Bits, "64-bit JSON");
Check(JsonSerializer.Deserialize<DRNumber128>(JsonSerializer.Serialize(b)).Bits == b.Bits, "128-bit JSON");

var accumulator = new ExactAccumulator();
for (int i = 0; i < 1024; i++)
    accumulator.AddFraction(1, 1_000_000_007);
Check(!accumulator.IsWide && accumulator.ToFraction() == (1024, 1_000_000_007), "exact accumulated state");
Check(accumulator.ToDRNumber128() == DRNumber128.FromFraction(1024, 1_000_000_007), "final rounding");
Check(GenericRemainder<DRNumber64>() == DRNumber64.FromFraction(-1, 6), "narrow Generic Math");
Check(GenericRemainder<DRNumber128>() == DRNumber128.FromFraction(-1, 6), "wide Generic Math");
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
Check(batchCorrect, "exact span reductions and merged batch statistics");
var separated = DRNumber128.FromBigInteger(BigInteger.One << 900);
bool performancePaths = (separated + DRNumber128.Parse("1/3")).Bits == separated.Bits &&
    DRNumber128.Remainder(DRNumber128.FromBigInteger(BigInteger.One << 200), DRNumber128.FromInt64(7), Rounding.BestFraction) ==
        DRNumber128.FromInt64(4);
Check(performancePaths, "separated addition, scaled remainder and compact parse");
Console.WriteLine("PASS local DRNumber.NET NuGet consumer with Generic Math, UTF-8 and exact batches");

static T GenericRemainder<T>() where T : INumber<T> => T.Parse("-5/3"u8, null) % T.CreateChecked(0.75m);

static void Check(bool success, string detail)
{
    if (!success)
        throw new InvalidOperationException($"Package test: {detail}");
}
