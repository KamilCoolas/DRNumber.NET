namespace DRNumber;

internal static class ResearchTrace
{
    // Calls are omitted by the compiler from the ordinary library build.
    [System.Diagnostics.Conditional("DRNUMBER_RESEARCH_TRACE")]
    internal static void Mark(string path)
    {
        if (AppContext.TryGetSwitch("DRNumber.ResearchTrace", out bool enabled) && enabled)
            Console.Error.WriteLine(path);
    }
}
