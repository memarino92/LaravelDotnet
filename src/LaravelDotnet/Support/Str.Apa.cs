namespace LaravelDotnet.Support;

public static partial class Str
{
    private static readonly HashSet<string> ApaMinorWords = new(StringComparer.Ordinal)
    {
        "and", "as", "but", "for", "if", "nor", "or", "so", "yet", "a", "an", "the", "at", "by", "in", "of", "off", "on", "per", "to", "up", "via",
        "et", "ou", "un", "une", "la", "le", "les", "de", "du", "des", "par", "à"
    };

    public static string Apa(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.AsSpan().Trim(" \n\r\t\v\0").IsEmpty) return value;
        var words = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        for (var index = 0; index < words.Length; index++)
        {
            var lower = Lower(words[index]);
            if (lower.Contains('-'))
                words[index] = string.Join('-', lower.Split('-').Select(part => IsApaMinor(part) ? part : ApaUpperFirst(part)));
            else
            {
                var followsPunctuation = index > 0 && words[index - 1][^1] is '.' or '!' or '?' or ':' or '—' or ',';
                words[index] = IsApaMinor(lower) && index > 0 && !followsPunctuation ? lower : ApaUpperFirst(lower);
            }
        }
        return string.Join(' ', words);
    }

    private static bool IsApaMinor(string word) => ApaMinorWords.Contains(word) && Length(word) <= 3;
    private static string ApaUpperFirst(string word) => word.Length == 0 ? word : Upper(Substr(word, 0, 1)) + Substr(word, 1);
}
