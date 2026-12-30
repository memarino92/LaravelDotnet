using System.Text.Json;

namespace LaravelDotnet.Support;

internal static class UnicodeTextProperties
{
    // Bits: PCRE letter/mark, PCRE number, mbstring lower/upper changes, PCRE letter, mark, symbol.
    private static readonly int[][] Ranges = Load();
    private static readonly Dictionary<int, int> AsciiEquivalents = LoadAsciiEquivalents();
    internal static int AsciiCaseEquivalent(int code) => AsciiEquivalents.GetValueOrDefault(code);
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
    private static Dictionary<int, int> LoadAsciiEquivalents()
    {
        using var source = typeof(UnicodeTextProperties).Assembly.GetManifestResourceStream("LaravelDotnet.Support.UnicodeTextProperties")!;
        using var document = JsonDocument.Parse(source);
        return document.RootElement.GetProperty("asciiCaseEquivalents").EnumerateObject()
            .ToDictionary(entry => int.Parse(entry.Name, System.Globalization.CultureInfo.InvariantCulture), entry => entry.Value.GetInt32());
    }
}
