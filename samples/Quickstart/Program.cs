using System.Text.Json;
using DRNumber;

if (!DRNumber64.TryFromFractionExact(1, 3, out var third))
    throw new InvalidOperationException("Expected an exact third");

var sum = third + DRNumber64.FromDecimal(0.125m);
var rounded = DRNumber64.Divide(DRNumber64.One, DRNumber64.FromInt64(1_000_000_007), Rounding.Binary);
Console.WriteLine($"Exact sum = {sum:G}, binary-policy result = {rounded:R}");

var accumulator = new ExactAccumulator();
accumulator.AddProduct(DRNumber128.FromDRNumber64(third), DRNumber128.FromInt64(3));
accumulator.AddFraction(1, 7);
var result = accumulator.ToDRNumber128();
Console.WriteLine($"Exact accumulated fraction = {accumulator.ToFraction()}");
Console.WriteLine($"Wire bytes = {Convert.ToHexString(result.ToBytes())}");
string json = JsonSerializer.Serialize(result);
Console.WriteLine($"JSON = {json}, round trip = {JsonSerializer.Deserialize<DRNumber128>(json) == result}");

Span<byte> utf8 = stackalloc byte[34];
if (!result.TryFormat(utf8, out int bytesWritten, "R", null) ||
    DRNumber128.Parse(utf8[..bytesWritten]).Bits != result.Bits)
    throw new InvalidOperationException("The UTF-8 raw word did not round-trip.");

DRNumber128[] x = [DRNumber128.One, DRNumber128.FromInt64(3), DRNumber128.FromInt64(5)];
DRNumber128[] y = [DRNumber128.FromInt64(7), DRNumber128.FromInt64(11), DRNumber128.FromInt64(15)];
var statistics = Statistics128.Summarize(x, y);
if (DRNumber128.Sum(x) != DRNumber128.FromInt64(9) ||
    DRNumber128.DotProduct(x, y) != DRNumber128.FromInt64(115) ||
    statistics.FitLine?.Slope != DRNumber128.FromInt64(2) ||
    GenericRemainder(result, DRNumber128.One) != DRNumber128.FromFraction(1, 7))
    throw new InvalidOperationException("Unexpected exact batch or Generic Math result.");

static T GenericRemainder<T>(T a, T b) where T : System.Numerics.INumber<T> => a % b;
