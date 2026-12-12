using System.Globalization;
using BenchmarkDotNet.Attributes;
using DRNumber;

[MemoryDiagnoser]
public class DivisionFallbackDiagnostics
{
    // DR128 BestFraction search rejections from DivisionChecks.
    internal const int CaseCount = 14;
    internal static readonly (string Left, string Right)[] Words =
    [
        ("1EE2FFFFFFFFFFFFFFFFFFFFFFFFFFFB", "1FFF800000000000000000000000000D"),
        ("1EE28000000000000000000000000003", "5FFFFFFFFFFFFFFFFFFFFFFFFFFFFFF7"),
        ("211C7FFFFFFFFFFFFFFFFFFFFFFFFFFB", "1FFF800000000000000000000000000D"),
        ("211C0000000000000000000000000003", "5FFFFFFFFFFFFFFFFFFFFFFFFFFFFFF7"),
        ("1EE751B61659CAC098FEC8B931F02C9C", "5FFFCD5351907A3D9B728AAB4973CF28"),
        ("210DF1E412F7D64825E76B75B29B59E2", "1FFF8EEFA56BFCAC8EA8053E81214B0C"),
        ("2115DA8073DC99D5A343D6E14B5F7D30", "1FFFC7A6428DE82B5371EE0F63C86E08"),
        ("211C19CB4834836815599FD344C9B17C", "5FFF9C8C256A4276E408A0213D39EC67"),
        ("1EF5706D3E9D83F3F37A42DC14D89E0E", "5FFFD43F5347D1984651CDC5D2F933CF"),
        ("1EF3F3A26FC11A0938509ADAC2422557", "5FFFF82C77919DB7D12F3BB207C78809"),
        ("1EE9EA517BB6B214ABE3B32F29C14FDD", "1FFFAEB3B18B0AD12D728121FD64536B"),
        ("1EEEA80F6E6D9C01C2DE048D2C55D1C6", "1FFF9EC62E6D9798351239ADB17EEC66"),
        ("1EE5E358314151DFF7AB350C73365E20", "1FFF94968B37B3B4BC2B3118B43E9522"),
        ("1EE74DB6635EE815514CFDBA6D3FC614", "5FFF822CE95F77095D00E7C5B8F6288A"),
    ];

    private (DRNumber128 Left, DRNumber128 Right)[] operands = [];

    [Params(Rounding.BestFraction, Rounding.Binary)]
    public Rounding Policy { get; set; }

    [GlobalSetup]
    public void Setup() => operands = Words.Select(pair => (Decode(pair.Left), Decode(pair.Right))).ToArray();

    [Benchmark(OperationsPerInvoke = CaseCount)]
    public UInt128 DivideCohort()
    {
        UInt128 checksum = 0;
        foreach (var (left, right) in operands)
            checksum ^= DRNumber128.Divide(left, right, Policy).Bits;
        return checksum;
    }

    internal static DRNumber128 Decode(string hex) =>
        DRNumber128.FromBits(UInt128.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
}

[MemoryDiagnoser]
public class DivisionBoundarySpecimens
{
    private DRNumber128 left, right;

    public IEnumerable<int> Cases => Enumerable.Range(1, DivisionFallbackDiagnostics.CaseCount);

    [ParamsSource(nameof(Cases))]
    public int Specimen { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var words = DivisionFallbackDiagnostics.Words[Specimen - 1];
        left = DivisionFallbackDiagnostics.Decode(words.Left);
        right = DivisionFallbackDiagnostics.Decode(words.Right);
    }

    [Benchmark]
    public UInt128 Divide() => DRNumber128.Divide(left, right, Rounding.BestFraction).Bits;
}
