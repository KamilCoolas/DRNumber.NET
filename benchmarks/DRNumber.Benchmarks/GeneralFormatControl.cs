using System.Globalization;
using BenchmarkDotNet.Attributes;
using DRNumber;

[MemoryDiagnoser]
public class WidthGeneralFormat
{
    private DRNumber64 compact64;
    private DRNumber128 compact128;

    [GlobalSetup]
    public void Setup()
    {
        compact64 = DRNumber64.FromFraction(1, 3);
        compact128 = DRNumber128.FromFraction(1, 3);
        if (String64() != "1/3" || String128() != "1/3" || Span64() != 3 || Span128() != 3)
            throw new InvalidOperationException("G-format control");
    }

    [Benchmark] public string String64() => compact64.ToString("G", CultureInfo.InvariantCulture);
    [Benchmark] public string String128() => compact128.ToString("G", CultureInfo.InvariantCulture);

    [Benchmark]
    public int Span64()
    {
        Span<char> buffer = stackalloc char[32];
        return compact64.TryFormat(buffer, out int written, "G", CultureInfo.InvariantCulture) ? written : 0;
    }

    [Benchmark]
    public int Span128()
    {
        Span<char> buffer = stackalloc char[32];
        return compact128.TryFormat(buffer, out int written, "G", CultureInfo.InvariantCulture) ? written : 0;
    }
}
