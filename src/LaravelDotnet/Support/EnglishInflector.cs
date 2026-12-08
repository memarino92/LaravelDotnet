using System.Collections.Frozen;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Support;

internal static class EnglishInflector
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex Uninflected;
    private static readonly FrozenDictionary<string, string> Irregular;
    private static readonly (Regex Pattern, string Replacement)[] Transformations;

    static EnglishInflector()
    {
        using var stream = typeof(EnglishInflector).Assembly.GetManifestResourceStream("LaravelDotnet.Support.EnglishSingularRules")!;
        using var document = JsonDocument.Parse(stream);
        var rules = document.RootElement;
        var patterns = rules.GetProperty("uninflected").EnumerateArray().Select(p => p.GetString());
        Uninflected = new Regex("^(?:" + string.Join('|', patterns) + ")$", Options);
        Irregular = rules.GetProperty("irregular").EnumerateObject()
            .ToFrozenDictionary(pair => pair.Name, pair => pair.Value.GetString()!, StringComparer.OrdinalIgnoreCase);
        Transformations = rules.GetProperty("transformations").EnumerateArray().Select(rule =>
        {
            var pattern = new Regex(rule[0].GetString()!, Options);
            // PHP replaces a reference to an absent capture with an empty string.
            var groups = pattern.GetGroupNames();
            var replacement = Regex.Replace(rule[1].GetString()!, @"\\([0-9]+)", reference =>
            {
                var group = reference.Groups[1].Value;
                return groups.Contains(group) ? "${" + group + "}" : "";
            });
            return (pattern, replacement);
        }).ToArray();
    }

    public static string Singular(string word)
    {
        if (word.Length == 0 || Uninflected.IsMatch(word)) return word;
        if (Irregular.TryGetValue(word, out var irregular)) return MatchCase(irregular, word);
        foreach (var (pattern, replacement) in Transformations)
            if (pattern.IsMatch(word)) return MatchCase(pattern.Replace(word, replacement), word);
        return word;
    }

    private static string MatchCase(string result, string word)
    {
        if (word == word.ToLowerInvariant()) return result.ToLowerInvariant();
        if (word == word.ToUpperInvariant()) return result.ToUpperInvariant();
        if (result.Length > 0 && word[0] is >= 'A' and <= 'Z')
            return char.ToUpperInvariant(result[0]) + result[1..];
        return result;
    }
}
