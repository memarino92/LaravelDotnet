using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public sealed partial class ConsoleFormatter
{
    private const string AnsiPattern = @"\x1B(?:\[[0-9;:]*m|\]8;[^;]*;[^\x1B]*\x1B\\)";
    private static readonly Regex Ansi = new(AnsiPattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    private static readonly Regex AnsiParts = new("(" + AnsiPattern + ")", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    private static readonly Regex RestoreCrLf = new(@"\r((?:" + AnsiPattern + @")+)(?=\n|$)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    private static readonly Regex LeadingSpace = new(@"^(?:[\x00\x09\x0B\x0D\x20]|" + AnsiPattern + ")+", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    private static readonly Regex Controls = new(@"[\p{Cc}\x7F]+", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    private static readonly Lazy<Dictionary<string, int[][]>> WidthTables = new(() =>
    {
        using var source = typeof(ConsoleFormatter).Assembly.GetManifestResourceStream("LaravelDotnet.ConsoleSupport.WidthData")!;
        using var document = JsonDocument.Parse(source);
        return new[] { "zero", "wide", "emoji" }.ToDictionary(name => name, name => document.RootElement.GetProperty(name).Deserialize<int[][]>()!);
    });
    private readonly Dictionary<string, int> charWidths = new(StringComparer.Ordinal);

    private string ApplyCurrent(string text, int width, ref int currentLineLength, ref bool lineBreak)
    {
        if (text.Length == 0) return "";
        if (width == 0 || text.Contains('\u001b') && Ansi.Replace(text, "").Length == 0)
        {
            text = UnescapeAngles(text); return Decorated ? StyleStack.Current.Apply(text) : text;
        }
        text = UnescapeAngles(text); var prefix = ""; var visible = text.Contains('\u001b') ? Ansi.Replace(text, "") : text;
        if (currentLineLength >= width)
        {
            if (text.Contains('\u001b'))
            {
                text = LeadingSpace.Replace(text, match => string.Concat(Ansi.Matches(match.Value).Select(value => value.Value)), 1);
                visible = visible.TrimStart(' ', '\t', '\r', '\0', '\v');
            }
            else text = visible = text.TrimStart(' ', '\t', '\r', '\0', '\v');
            lineBreak = visible.Length == 0;
            if (lineBreak) return text.Length == 0 || !Decorated ? text : StyleStack.Current.Apply(text);
            if (visible[0] != '\n') prefix = "\n";
            currentLineLength = 0;
        }
        var trailing = visible[visible.TrimEnd('\r', '\n').Length..];
        if (currentLineLength != 0)
        {
            var lines = text.Split('\n', 2); var eol = "\n";
            if (lines.Length > 1 && lines[0].EndsWith('\r')) { lines[0] = lines[0][..^1]; eol = "\r\n"; }
            var count = width - currentLineLength; var widths = GetWidths(lines[0]);
            if (widths.Length > 0)
            {
                var room = count; count = widths.Length;
                for (var index = 0; index < widths.Length; index++) if ((room -= widths[index]) < 0) { count = index; break; }
            }
            prefix = (count != 0 ? Slice(lines[0], 0, count) : "") + "\n";
            text = count != 0 ? Slice(lines[0], count) : lines[0];
            if (lines.Length > 1)
            {
                if (text.Length != 0) text += eol; else prefix = prefix[..^1] + eol;
                text += lines[1];
            }
        }
        text = prefix + AddLineBreaks(text, width);
        if (text.Contains('\u001b'))
        {
            var parts = AnsiParts.Split(text); var sequences = ""; var index = parts.Length - 1;
            for (; index >= 0; index--)
                if (index % 2 != 0) sequences = parts[index] + sequences;
                else { parts[index] = parts[index].TrimEnd('\r', '\n'); if (parts[index].Length != 0) break; }
            text = string.Concat(parts.Take(index + 1)) + sequences;
        }
        else text = text.TrimEnd('\r', '\n');
        text += trailing;
        var resultLines = text.Split('\n');
        for (var index = 0; index < resultLines.Length; index++)
        {
            var length = GetWidths(resultLines[index]).Sum();
            if (length == 0) length = HelperLength(resultLines[index].Contains('\u001b') ? Ansi.Replace(resultLines[index], "") : resultLines[index]);
            currentLineLength = index == 0 ? currentLineLength + length : length;
        }
        if (Decorated) for (var index = 0; index < resultLines.Length; index++) resultLines[index] = StyleStack.Current.Apply(resultLines[index]);
        return string.Join('\n', resultLines);
    }
    private string AddLineBreaks(string text, int width)
    {
        var widths = GetWidths(text); var chars = new List<(string Prefix, string Text)>(); var pending = ""; var mask = new StringBuilder();
        foreach (var token in Tokens(text))
        {
            if (IsAnsi(token)) { pending += token; continue; }
            chars.Add((pending, token)); pending = ""; mask.Append(token is "\n" or "\r\n" ? '#' : token == " " ? ' ' : '?');
        }
        if (chars.Count == 0) return pending;
        var skeleton = mask.ToString(); var trimmed = skeleton.TrimEnd('#');
        skeleton = (widths.Length > 0 ? WrapMask(trimmed, width, widths) : Str.WordWrap(trimmed, width, "#", true)) + skeleton[trimmed.Length..];
        var result = new StringBuilder(text.Length); var position = 0;
        foreach (var character in skeleton)
        {
            if (character == '#')
            {
                var eol = "\n";
                if (position < chars.Count && chars[position].Text is "\n" or "\r\n" or " ")
                {
                    eol = chars[position].Text == " " ? "\n" : chars[position].Text; result.Append(chars[position++].Prefix);
                }
                result.Append(eol);
            }
            else { var entry = chars[position++]; result.Append(entry.Prefix).Append(entry.Text); }
        }
        return result.Append(pending).ToString();
    }
    private static string WrapMask(string mask, int width, int[] widths)
    {
        var result = new StringBuilder(mask.Length); var start = 0; var lastSpace = 0; var lineWidth = 0;
        for (var index = 0; index < mask.Length; index++)
        {
            if (mask[index] == '#') { result.Append(mask.AsSpan(start, index + 1 - start)); start = lastSpace = index + 1; lineWidth = 0; continue; }
            if (mask[index] == ' ')
            {
                if (lineWidth >= width) { result.Append(mask.AsSpan(start, index - start)).Append('#'); start = index + 1; lineWidth = 0; } else lineWidth++;
                lastSpace = index; continue;
            }
            if (lineWidth + widths[index] > width && start < lastSpace)
            {
                result.Append(mask.AsSpan(start, lastSpace - start)).Append('#'); start = lastSpace = lastSpace + 1; lineWidth = widths.Skip(start).Take(index - start).Sum();
            }
            if (lineWidth != 0 && lineWidth + widths[index] > width) { result.Append(mask.AsSpan(start, index - start)).Append('#'); start = lastSpace = index; lineWidth = 0; }
            lineWidth += widths[index];
        }
        return result.Append(mask.AsSpan(start)).ToString();
    }
    private static string[] Elements(string text)
    {
        text = text.Normalize(NormalizationForm.FormC); var result = new List<string>(); var iterator = StringInfo.GetTextElementEnumerator(text);
        while (iterator.MoveNext()) result.Add(iterator.GetTextElement()); return result.ToArray();
    }
    private static IEnumerable<string> Tokens(string text)
    {
        foreach (var part in AnsiParts.Split(text))
            if (part.Length != 0) { if (IsAnsi(part)) yield return part; else foreach (var element in Elements(part)) yield return element; }
    }
    private static bool IsAnsi(string value) => value.Contains('\u001b') && Ansi.IsMatch(value);
    private static string Slice(string text, int from, int? length = null)
    {
        if (!text.Contains('\u001b'))
        {
            if (text.All(character => character < 128 && character != '\r'))
            {
                var offset = from < 0 ? Math.Max(0, text.Length + from) : Math.Min(from, text.Length);
                var count = length is null ? text.Length - offset : length < 0 ? Math.Max(0, text.Length + length.Value - offset) : Math.Min(length.Value, text.Length - offset);
                return text.Substring(offset, count);
            }
            var elements = Elements(text); var start = from < 0 ? Math.Max(0, elements.Length + from) : from;
            return string.Concat(elements.Skip(start).Take(length is null ? int.MaxValue : length < 0 ? Math.Max(0, elements.Length + length.Value - start) : length.Value));
        }
        var result = new StringBuilder(); var position = 0;
        foreach (var token in Tokens(text))
        {
            var ansi = IsAnsi(token);
            if (position >= from && (length is null || position < from + length || ansi && position == from + length) && (!ansi || from == 0 || position > from)) result.Append(token);
            if (!ansi) position++;
        }
        return result.ToString();
    }
    private int[] GetWidths(string text)
    {
        if (!text.EnumerateRunes().Any(rune => rune.Value > 0x10ff)) return [];
        var widths = new List<int>(); var wide = false;
        foreach (var token in Tokens(text))
        {
            if (IsAnsi(token)) continue;
            var width = 1;
            if (Encoding.UTF8.GetByteCount(token) > 2 && !charWidths.TryGetValue(token, out width))
            {
                width = HelperWidth(token); if (charWidths.Count >= 4096) charWidths.Clear(); charWidths[token] = width;
            }
            widths.Add(width); wide |= width > 1;
        }
        return wide ? widths.ToArray() : [];
    }
    internal static int HelperLength(string text) => text.All(character => character < 128 && character != '\r') ? text.Length : Elements(text).Length;
    private static bool InRanges(int code, string name)
    {
        var ranges = WidthTables.Value[name]; var low = 0; var high = ranges.Length - 1;
        while (low <= high) { var middle = (low + high) / 2; if (code < ranges[middle][0]) high = middle - 1; else if (code > ranges[middle][1]) low = middle + 1; else return true; }
        return false;
    }
    internal static int HelperWidth(string text)
    {
        var controls = Controls.Matches(text).Count; text = Controls.Replace(text, "").Normalize(NormalizationForm.FormC);
        var width = 0; int? last = null; var lastWidth = 0; var joined = false;
        foreach (var rune in text.EnumerateRunes())
        {
            var code = rune.Value;
            if (joined) { joined = false; if (code > 127 && InRanges(code, "emoji")) continue; }
            if (code is >= 0x20 and < 0x7f) { width++; last = code; lastWidth = 1; continue; }
            if (code is 0 or 0x034f or 0x061c or 0x180e or 0x2028 or 0x2029 or 0xfeff || code is >= 0x1160 and <= 0x11ff or >= 0x200b and <= 0x200f or >= 0x202a and <= 0x202e or >= 0x2060 and <= 0x206f or >= 0xd7b0 and <= 0xd7ff or >= 0xfff0 and <= 0xfffb)
            { joined = code == 0x200d && last is > 127 && InRanges(last.Value, "emoji"); continue; }
            if (code == 0xfe0f) { if (last is not null && lastWidth == 1 && InRanges(last.Value, "emoji")) { width++; lastWidth = 2; } continue; }
            if (code is >= 0x13430 and <= 0x1343f or >= 0x1bca0 and <= 0x1bca3 or >= 0x1d173 and <= 0x1d17a or >= 0xe0000 and <= 0xe0fff) continue;
            if (code is >= 0x1f3fb and <= 0x1f3ff && last is > 127 && InRanges(last.Value, "emoji")) { if (lastWidth == 1) { width++; lastWidth = 2; } continue; }
            if (InRanges(code, "zero")) continue;
            lastWidth = InRanges(code, "wide") ? 2 : 1; width += lastWidth; last = code;
        }
        return width + controls;
    }
}
