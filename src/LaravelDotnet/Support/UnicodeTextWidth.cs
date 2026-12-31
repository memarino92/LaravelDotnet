using System.Text;
using System.Text.Json;

namespace LaravelDotnet.Support;

internal static class UnicodeTextWidth
{
    private static readonly int[][] Ranges = Load();
    internal static long Measure(string value)
    {
        long width = 0;
        foreach (var rune in value.EnumerateRunes()) width += ScalarWidth(rune.Value);
        return width;
    }
    internal static string Prefix(string value, int limit)
    {
        var available = limit < 0 ? Measure(value) + limit : limit;
        if (available < 0) throw new ArgumentOutOfRangeException(nameof(limit), "The negative limit exceeds the input display width.");
        var offset = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            var width = ScalarWidth(rune.Value);
            if (width > available) break;
            offset += rune.Utf16SequenceLength;
            available -= width;
        }
        return value[..offset];
    }
    private static int ScalarWidth(int code)
    {
        var low = 0;
        var high = Ranges.Length - 1;
        while (low <= high)
        {
            var middle = low + (high - low) / 2;
            var range = Ranges[middle];
            if (code < range[0]) high = middle - 1;
            else if (code > range[1]) low = middle + 1;
            else return range[2];
        }
        return 1;
    }
    private static int[][] Load()
    {
        using var source = typeof(UnicodeTextWidth).Assembly.GetManifestResourceStream("LaravelDotnet.Support.UnicodeTextWidth")!;
        using var document = JsonDocument.Parse(source);
        return document.RootElement.GetProperty("ranges").Deserialize<int[][]>()!;
    }
}
