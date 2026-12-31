using System.Text;

namespace LaravelDotnet.Support;

public static partial class Str
{
    public static string Initials(string value, bool capitalize = false)
    {
        ArgumentNullException.ThrowIfNull(value);
        var words = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var initials = string.Concat(words.Select(word => Rune.GetRuneAt(word, 0).ToString()));
        return capitalize ? Upper(initials) : initials;
    }

    public static string Ucwords(string value, string separators = " \t\r\n\f\v")
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentException.ThrowIfNullOrEmpty(separators);
        var boundaries = separators.EnumerateRunes().Select(rune => rune.Value).ToHashSet();
        var runes = value.EnumerateRunes().ToArray();
        var result = new StringBuilder(value.Length);
        var index = 0;
        if (runes.Length > 0 && UnicodeCasing.IsLowercaseLetter(runes[0]))
        {
            result.Append(Upper(runes[0].ToString()));
            index++;
        }
        for (; index < runes.Length; index++)
        {
            result.Append(runes[index].ToString());
            if (boundaries.Contains(runes[index].Value) && index + 1 < runes.Length && UnicodeCasing.IsLowercaseLetter(runes[index + 1]))
                result.Append(Upper(runes[++index].ToString()));
        }
        return result.ToString();
    }
}
