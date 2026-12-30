using System.Text.Json;

namespace LaravelDotnet.Validation;

// Adapts ICU 77.1's augmented-script/restriction-level policy used by Egulias.
// See LICENSE.icu.md and LICENSE.unicode.md; data is pinned to Unicode 16.0.0.
internal static class EmailSpoofValidation
{
    private sealed record Range(int Start, int End, HashSet<string> Scripts);
    private sealed record ScriptData(Range[] Scripts, Range[] Extensions);
    private static readonly ScriptData Data = Load();
    private static readonly HashSet<string> Unknown = new(StringComparer.Ordinal) { "Zzzz" };

    internal static bool Passes(string text)
    {
        HashSet<string>? resolved = null;
        HashSet<string>? withoutLatin = null;
        foreach (var rune in text.EnumerateRunes())
        {
            var scripts = Find(Data.Extensions, rune.Value) ?? Find(Data.Scripts, rune.Value) ?? Unknown;
            // Common/Inherited augmented scripts represent every script and do not narrow intersections.
            if (scripts.Contains("Zyyy") || scripts.Contains("Zinh")) continue;
            if (resolved is null) resolved = new(scripts, StringComparer.Ordinal);
            else resolved.IntersectWith(scripts);
            if (scripts.Contains("Latn")) continue;
            if (withoutLatin is null) withoutLatin = new(scripts, StringComparer.Ordinal);
            else withoutLatin.IntersectWith(scripts);
        }
        // ICU defaults to HIGHLY_RESTRICTIVE: one resolved script, or Latin with an East Asian combination.
        return resolved is null || resolved.Count != 0 || withoutLatin is not null &&
            (withoutLatin.Contains("Jpan") || withoutLatin.Contains("Kore") || withoutLatin.Contains("Hanb"));
    }

    private static HashSet<string>? Find(Range[] ranges, int code)
    {
        var first = 0; var last = ranges.Length - 1;
        while (first <= last)
        {
            var middle = first + (last - first) / 2;
            var range = ranges[middle];
            if (code < range.Start) last = middle - 1;
            else if (code > range.End) first = middle + 1;
            else return range.Scripts;
        }
        return null;
    }

    private static ScriptData Load()
    {
        using var stream = typeof(EmailSpoofValidation).Assembly.GetManifestResourceStream("LaravelDotnet.Validation.UnicodeScripts")!;
        using var document = JsonDocument.Parse(stream);
        if (document.RootElement.GetProperty("version").GetString() != "16.0.0") throw new InvalidOperationException("Unexpected Unicode script data version.");
        var sets = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        Range[] Read(string name) => document.RootElement.GetProperty(name).EnumerateArray().Select(row =>
        {
            var names = row[2].GetString()!;
            if (!sets.TryGetValue(names, out var scripts))
            {
                scripts = new(names.Split(' '), StringComparer.Ordinal);
                if (scripts.Contains("Hani")) scripts.UnionWith(["Hanb", "Jpan", "Kore"]);
                if (scripts.Contains("Hira") || scripts.Contains("Kana")) scripts.Add("Jpan");
                if (scripts.Contains("Hang")) scripts.Add("Kore");
                if (scripts.Contains("Bopo")) scripts.Add("Hanb");
                sets.Add(names, scripts);
            }
            return new Range(row[0].GetInt32(), row[1].GetInt32(), scripts);
        }).ToArray();
        return new(Read("scripts"), Read("extensions"));
    }
}
