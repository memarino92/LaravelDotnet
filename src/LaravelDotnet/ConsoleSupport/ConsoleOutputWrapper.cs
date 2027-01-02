using System.Text;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

// Adapted from Symfony Console OutputWrapper (Fabien Potencier and Krisztián Ferenczi).
// See LICENSE.symfony.md. Its wrapping expression credits user557597 (SLN):
// https://stackoverflow.com/a/20434776/1476819
internal static class ConsoleOutputWrapper
{
    internal static string Wrap(string text, int width)
    {
        if (width == 0) return text;
        const string filler = "\ufdd0";
        var wide = new Dictionary<string, string>(StringComparer.Ordinal); var clusters = false;
        foreach (var character in Str.MatchAll(@"#(?=[^\x00-\x7F]|.\p{M})\X#u", text).All().Values.Cast<string>().Distinct(StringComparer.Ordinal))
        {
            clusters |= character.EnumerateRunes().Count() > 1; var size = Math.Min(ConsoleHelper.Width(character), width);
            if (!text.Contains(filler, StringComparison.Ordinal) && size > 1) wide[character] = character + new string('\ufdd0', size - 1);
        }
        if (wide.Count > 0) text = Str.Swap(wide, text);
        var code = 0xf0000; string marker; do { marker = char.ConvertFromUtf32(code++); } while (text.Contains(marker, StringComparison.Ordinal));
        var tags = new List<string>();
        const string tagPattern = @"(?<!\\)<(?:(?:[a-z](?:[^\\<>]++|\\.)*+)|/(?:[a-z][^<>]*+)?)>";
        text = Str.ReplaceMatches("#" + tagPattern + "#iux", (Func<IReadOnlyDictionary<string, string>, object?>)(match => { tags.Add(match["0"]); return marker; }), text)!;
        var escapes = text.Contains(@"\<", StringComparison.Ordinal) || text.Contains(@"\>", StringComparison.Ordinal);
        var urls = Str.IsMatch(@"#https?://\S+#i", text); width = Math.Min(width, tags.Count > 0 || escapes || urls || clusters ? 900 : 65535);
        var characterPattern = escapes || clusters ? "(?&char)" : "."; var cutCharacter = urls ? "(?!(?&url))" + characterPattern : characterPattern;
        var row = tags.Count > 0 ? $"(?:(?:{marker}*+{characterPattern}){{1,{width}}}{marker}*+|{marker}++)" : $"{characterPattern}{{1,{width}}}";
        var cut = tags.Count > 0 ? $"(?:(?:{marker}*+{cutCharacter}){{1,{width}}}|{marker}++)" : urls ? $"(?:{cutCharacter}){{1,{width}}}" : row;
        var url = urls ? $@"|{marker}*+[^\s<{marker}]{{0,{width}}}?{marker}*+https?://\S+[^\S\r\n]?" : "";
        if (wide.Count > 0) { row += "(?!" + filler + ")"; cut += "(?!" + filler + ")"; }
        if (text.Contains("\r\n", StringComparison.Ordinal)) { row += @"(?!(?<=\r)\n)"; cut += @"(?!(?<=\r)\n)"; }
        var pattern = $@"#(?:((?>({row})((?<=[^\S\r\n])[^\S\r\n]?|(?=\r?\n)|$|[^\S\r\n])){url}|({cut}))(?:\r?\n)?|(?:\r?\n|$))(?(DEFINE)(?<url>https?://\S+)(?<char>(?>\\[<>]|{(clusters ? @"(?:\r|(?!\n)\X)" : ".")})))#imux";
        var result = (Str.ReplaceMatches(pattern, "$1\n", text) ?? "").TrimEnd('\n');
        if (tags.Count > 0)
        {
            var parts = result.Split(marker, StringSplitOptions.None); var restored = new StringBuilder(parts[0]);
            for (var index = 1; index < parts.Length; index++) restored.Append(tags[index - 1]).Append(parts[index]); result = restored.ToString();
        }
        if (wide.Count > 0) result = result.Replace(filler, "", StringComparison.Ordinal);
        return result.Replace(" \n", "\n", StringComparison.Ordinal);
    }
}
