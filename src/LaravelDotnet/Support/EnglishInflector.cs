using System.Collections.Frozen;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Support;

internal sealed class EnglishInflector
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private readonly Regex uninflected;
    private readonly FrozenDictionary<string, string> irregular;
    private readonly (Regex Pattern, string Replacement)[] transformations;
    internal static EnglishInflector Singular { get; }
    internal static EnglishInflector Plural { get; }

    static EnglishInflector()
    {
        using var stream = typeof(EnglishInflector).Assembly.GetManifestResourceStream("LaravelDotnet.Support.EnglishInflectionRules")!;
        using var document = JsonDocument.Parse(stream);
        Singular = new(document.RootElement.GetProperty("singular"));
        Plural = new(document.RootElement.GetProperty("plural"));
    }

    private EnglishInflector(JsonElement rules)
    {
        var patterns = rules.GetProperty("uninflected").EnumerateArray().Select(p => p.GetString());
        uninflected = new Regex("^(?:" + string.Join('|', patterns) + ")$", Options);
        irregular = rules.GetProperty("irregular").EnumerateObject()
            .ToFrozenDictionary(pair => pair.Name, pair => pair.Value.GetString()!, StringComparer.OrdinalIgnoreCase);
        transformations = rules.GetProperty("transformations").EnumerateArray().Select(rule =>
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

    public string Inflect(string word)
    {
        if (word.Length == 0 || uninflected.IsMatch(word)) return word;
        if (irregular.TryGetValue(word, out var substitute)) return MatchCase(substitute, word);
        foreach (var (pattern, replacement) in transformations)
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
