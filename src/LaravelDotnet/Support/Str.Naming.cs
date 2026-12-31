using System.Text;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Support;

public static partial class Str
{
    private static readonly Regex NamingAcronyms = new(@"(^|[-_ \s])([A-Z]+)(?=[-_ \s]|$)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public static string Studly(string value, bool normalize = false)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (normalize) value = NamingAcronyms.Replace(value, match => match.Groups[1].Value + Lower(match.Groups[2].Value));
        var words = value.Replace('-', ' ').Replace('_', ' ').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Concat(words.Select(Ucfirst));
    }
    public static string Pascal(string value, bool normalize = false) => Studly(value, normalize);
    public static string Camel(string value) => Lcfirst(Studly(value));
    public static string Kebab(string value) => Snake(value, "-");

    public static string Snake(string value, string delimiter = "_")
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(delimiter);
        if (value.Length > 0 && value.All(character => character is >= 'a' and <= 'z')) return value;
        // PHP ucwords() capitalizes ASCII bytes after its default ASCII separators.
        var title = new StringBuilder(value.Length);
        var wordStart = true;
        foreach (var character in value)
        {
            if (!char.IsWhiteSpace(character))
                title.Append(wordStart && character is >= 'a' and <= 'z' ? (char)(character - 32) : character);
            wordStart = character is ' ' or '\t' or '\r' or '\n' or '\v' or '\f';
        }
        var runes = title.ToString().EnumerateRunes().ToArray();
        var result = new StringBuilder(title.Length);
        for (var index = 0; index < runes.Length; index++)
        {
            var text = runes[index].ToString();
            if (index + 1 < runes.Length && runes[index + 1].Value is >= 'A' and <= 'Z')
                AppendPhpReplacement(result, "$1" + delimiter, text, text);
            else result.Append(text);
        }
        return Lower(result.ToString());
    }

    private static void AppendPhpReplacement(StringBuilder output, string replacement, string fullMatch, string? firstCapture = null)
    {
        for (var index = 0; index < replacement.Length; index++)
        {
            var character = replacement[index];
            if (character is '$' or '\\' && index + 1 < replacement.Length)
            {
                var next = index + 1;
                var braced = character == '$' && replacement[next] == '{';
                if (braced) next++;
                if (next < replacement.Length && char.IsAsciiDigit(replacement[next]))
                {
                    var group = replacement[next++] - '0';
                    if (next < replacement.Length && char.IsAsciiDigit(replacement[next])) group = group * 10 + replacement[next++] - '0';
                    if (!braced || next < replacement.Length && replacement[next] == '}')
                    {
                        output.Append(group switch { 0 => fullMatch, 1 => firstCapture, _ => null });
                        index = braced ? next : next - 1;
                        continue;
                    }
                }
                if (character == '\\' && replacement[index + 1] is '\\' or '$') { output.Append(replacement[++index]); continue; }
            }
            output.Append(character);
        }
    }
}
