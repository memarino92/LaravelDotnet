using System.Text;

namespace LaravelDotnet.Support;

public static partial class Str
{
    public static string Deduplicate(string value, string characters = " ")
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentException.ThrowIfNullOrEmpty(characters);
        if (!IsValidReplacementText(value)) throw new ArgumentException("Deduplication requires valid Unicode text.", nameof(value));
        if (!IsValidReplacementText(characters)) throw new ArgumentException("Deduplication requires valid Unicode characters.", nameof(characters));
        var last = characters.EnumerateRunes().Last().ToString();
        var output = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length;)
        {
            if (value.AsSpan(index).StartsWith(characters, StringComparison.Ordinal))
            {
                var end = index + characters.Length;
                while (value.AsSpan(end).StartsWith(last, StringComparison.Ordinal)) end += last.Length;
                AppendPhpReplacement(output, characters, value[index..end]);
                index = end;
            }
            else
            {
                var rune = Rune.GetRuneAt(value, index);
                output.Append(rune.ToString());
                index += rune.Utf16SequenceLength;
            }
        }
        return output.ToString();
    }

    public static string Deduplicate(string value, IEnumerable<string> characters)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(characters);
        foreach (var term in characters) value = Deduplicate(value, term);
        return value;
    }
}
