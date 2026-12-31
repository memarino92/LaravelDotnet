using System.Globalization;
using System.Text;
using System.Text.Json;

namespace LaravelDotnet.Support;

internal static class UnicodeCasing
{
    private sealed record Tables(Dictionary<int, string> Lower, Dictionary<int, string> Upper, Dictionary<int, string> Title, int[][] Ranges);
    private static readonly Tables Data = Load();
    internal static bool IsLowercaseLetter(Rune rune) => (Flags(rune.Value) & 4) != 0;
    internal static bool IsUppercaseLetter(Rune rune) => (Flags(rune.Value) & 8) != 0;

    internal static string Title(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var runes = value.EnumerateRunes().ToArray();
        var output = new StringBuilder(value.Length);
        var lower = false;
        for (var index = 0; index < runes.Length; index++)
        {
            var rune = runes[index];
            if (lower && rune.Value == 0x3a3 && HasCasedNeighbor(runes, index, -1) && !HasCasedNeighbor(runes, index, 1))
                output.Append('\u03c2');
            else output.Append((lower ? Data.Lower : Data.Title).GetValueOrDefault(rune.Value, rune.ToString()));
            var flags = Flags(rune.Value);
            if ((flags & 2) == 0) lower = (flags & 1) != 0;
        }
        return output.ToString();
    }

    internal static string Convert(string value, bool upper, bool firstOnly = false)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length == 0) return value;
        var mapping = upper ? (firstOnly ? Data.Title : Data.Upper) : Data.Lower;
        if (firstOnly)
        {
            var first = Rune.GetRuneAt(value, 0);
            return mapping.GetValueOrDefault(first.Value, first.ToString()) + value[first.Utf16SequenceLength..];
        }
        var runes = value.EnumerateRunes().ToArray();
        var output = new StringBuilder(value.Length);
        for (var index = 0; index < runes.Length; index++)
        {
            var rune = runes[index];
            if (!upper && rune.Value == 0x3a3 && HasCasedNeighbor(runes, index, -1) && !HasCasedNeighbor(runes, index, 1))
                output.Append('\u03c2');
            else output.Append(mapping.GetValueOrDefault(rune.Value, rune.ToString()));
        }
        return output.ToString();
    }

    private static bool HasCasedNeighbor(Rune[] runes, int index, int direction)
    {
        for (index += direction; index >= 0 && index < runes.Length; index += direction)
        {
            var flags = Flags(runes[index].Value);
            if ((flags & 2) != 0) continue;
            return (flags & 1) != 0;
        }
        return false;
    }
    private static int Flags(int code)
    {
        var low = 0;
        var high = Data.Ranges.Length - 1;
        while (low <= high)
        {
            var middle = low + (high - low) / 2;
            var range = Data.Ranges[middle];
            if (code < range[0]) high = middle - 1;
            else if (code > range[1]) low = middle + 1;
            else return range[2];
        }
        return 0;
    }
    private static Tables Load()
    {
        using var source = typeof(UnicodeCasing).Assembly.GetManifestResourceStream("LaravelDotnet.Support.UnicodeCasing")!;
        using var document = JsonDocument.Parse(source);
        Dictionary<int, string> Mapping(string property) => document.RootElement.GetProperty(property).EnumerateObject()
            .ToDictionary(entry => int.Parse(entry.Name, CultureInfo.InvariantCulture), entry => entry.Value.GetString()!);
        return new(Mapping("lower"), Mapping("upper"), Mapping("title"), document.RootElement.GetProperty("ranges").Deserialize<int[][]>()!);
    }
}
