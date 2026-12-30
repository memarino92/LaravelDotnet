using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace LaravelDotnet.Support;

internal static class UnicodeCase
{
    private static readonly FrozenDictionary<int, bool[]> Exceptions = LoadExceptions();

    internal static bool IsUnchanged(string text, bool upper)
    {
        for (var index = 0; index < text.Length;)
        {
            if (!Rune.TryGetRuneAt(text, index, out var rune)) return false;
            if (Exceptions.TryGetValue(rune.Value, out var changes))
            {
                if (changes[upper ? 1 : 0]) return false;
            }
            else if ((upper ? Rune.ToUpperInvariant(rune) : Rune.ToLowerInvariant(rune)) != rune) return false;
            index += rune.Utf16SequenceLength;
        }
        return true;
    }

    private static FrozenDictionary<int, bool[]> LoadExceptions()
    {
        using var source = typeof(UnicodeCase).Assembly.GetManifestResourceStream("LaravelDotnet.Support.UnicodeCaseExceptions")!;
        return JsonSerializer.Deserialize<Dictionary<string, bool[]>>(source)!
            .ToFrozenDictionary(pair => int.Parse(pair.Key, NumberStyles.HexNumber, CultureInfo.InvariantCulture), pair => pair.Value);
    }
}
