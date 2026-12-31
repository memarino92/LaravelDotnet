using System.Text;

namespace LaravelDotnet.Support;

public static partial class Str
{
    private const string LimitTrimCharacters = " \n\r\t\v\0";
    public static string Limit(string value, int limit = 100, string? end = "...", bool preserveWords = false)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (UnicodeTextWidth.Measure(value) <= limit) return value;
        if (!preserveWords) return UnicodeTextWidth.Prefix(value, limit).AsSpan().TrimEnd(LimitTrimCharacters).ToString() + end;
        var markupText = PhpMarkupText.Strip(value);
        var normalized = new StringBuilder(markupText.Length);
        var newline = false;
        foreach (var character in markupText)
        {
            var currentNewline = character is '\n' or '\r';
            if (!currentNewline || !newline) normalized.Append(currentNewline ? ' ' : character);
            newline = currentNewline;
        }
        var text = normalized.ToString().AsSpan().Trim(LimitTrimCharacters).ToString();
        var trimmed = UnicodeTextWidth.Prefix(text, limit).AsSpan().TrimEnd(LimitTrimCharacters).ToString();
        if (CharAt(text, limit) == " ") return trimmed + end;
        var lastSpace = trimmed.AsSpan().LastIndexOfAny(" \t\r\n\v\f");
        return (lastSpace >= 0 ? trimmed[..lastSpace] : trimmed) + end;
    }
}
