using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;

[assembly: SupportedOSPlatform("browser")]

namespace DRNumber.Playground;

internal static partial class Program
{
    private static void Main() { }

    [JSExport]
    internal static string Version() => Engine.Version;

    [JSExport]
    internal static string Calculate(string module, int width, bool binary, string operation, string first, string second)
    {
        try
        {
            return JsonSerializer.Serialize(Engine.Calculate(module, width, binary, operation, first, second),
                OutputJsonContext.Default.DictionaryStringString);
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException or ArithmeticException)
        {
            return JsonSerializer.Serialize(new Dictionary<string, string> { ["Error"] = exception.Message },
                OutputJsonContext.Default.DictionaryStringString);
        }
    }
}
