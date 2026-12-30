using System.Text.Json;

namespace LaravelDotnet.Support;

internal static class UnicodeTextProperties
{
    // Bits: PCRE letter/mark, PCRE number, mbstring lower changes, mbstring upper changes.
    private static readonly int[][] Ranges = Load();
    internal static int Flags(int code)
    {
        var low = 0; var high = Ranges.Length - 1;
        while (low <= high)
        {
            var middle = low + (high - low) / 2;
            var range = Ranges[middle];
            if (code < range[0]) high = middle - 1;
            else if (code > range[1]) low = middle + 1;
            else return range[2];
        }
        return 0;
    }
    private static int[][] Load()
    {
        using var source = typeof(UnicodeTextProperties).Assembly.GetManifestResourceStream("LaravelDotnet.Support.UnicodeTextProperties")!;
        using var document = JsonDocument.Parse(source);
        return document.RootElement.GetProperty("ranges").Deserialize<int[][]>()!;
    }
}
