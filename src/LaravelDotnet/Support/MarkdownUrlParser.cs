using System.Text;
using System.Text.Json;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using PCRE;

namespace LaravelDotnet.Support;

// Adapts League CommonMark 2.13.1 UrlAutolinkParser; see LICENSE.commonmark.md.
// Its URL expression derives from Symfony; see LICENSE.symfony.md.
internal sealed class MarkdownUrlParser : InlineParser
{
    private static readonly Dictionary<string, string> Patterns = LoadPatterns();
    private readonly string[] prefixes;
    private readonly string defaultProtocol;
    private readonly PcreRegex8Bit host;
    private readonly PcreRegex8Bit tail = Compile(Patterns["PATH_QUERY_FRAGMENT_REGEX"]);
    private readonly PcreRegex8Bit linkTail = Compile(Patterns["LINK_TEXT_REGEX"]);
    private readonly PcreRegex8Bit queryTail = Compile(Patterns["QUERY_CONTINUATION_REGEX"]);
    private static readonly PcreRegex8Bit UnicodeHost = Compile(@"/[^\x00-\x7F\p{P}\x{A0}\x{1680}\x{2000}-\x{200A}\x{202F}\x{205F}\x{3000}]++/uA");
    private static readonly PcreRegex8Bit LetterNumberMark = Compile(@"/[\pL\pN\pM]/uA");
    private string? cachedText;
    private string? failedText;
    private byte[] bytes = [];
    private int[] positions = [];
    internal MarkdownUrlParser(MarkdownSettings settings)
    {
        var protocols = settings.Strings("autolink/allowed_protocols", ["http", "https", "ftp"]);
        defaultProtocol = settings.Text("autolink/default_protocol", "http");
        prefixes = ["www.", .. protocols.Select(protocol => protocol + "://")];
        OpeningCharacters = prefixes.SelectMany(prefix => new[] { prefix[0], char.ToUpperInvariant(prefix[0]), char.ToLowerInvariant(prefix[0]) }).Distinct().ToArray();
        var quoted = protocols.Select(protocol => Encoding.UTF8.GetString(Str.QuoteRegexText(Encoding.UTF8.GetBytes(protocol))).Replace("~", "\\~", StringComparison.Ordinal));
        host = Compile(Patterns["REGEX"].Replace("%%", "%", StringComparison.Ordinal).Replace("%s", string.Join("|", quoted), StringComparison.Ordinal));
    }
    private static Dictionary<string, string> LoadPatterns()
    {
        using var stream = typeof(MarkdownUrlParser).Assembly.GetManifestResourceStream("LaravelDotnet.Support.MarkdownUrlPatterns")!;
        using var json = JsonDocument.Parse(stream);
        return json.RootElement.EnumerateObject().Where(property => property.Value.ValueKind == JsonValueKind.String).ToDictionary(property => property.Name, property => property.Value.GetString()!, StringComparer.Ordinal);
    }
    private static PcreRegex8Bit Compile(string pattern) => PhpRegex.Compile(Encoding.UTF8.GetBytes(pattern)) ?? throw new ArgumentException("Invalid Markdown autolink protocol configuration.", "options");
    private void Cache(string text)
    {
        if (ReferenceEquals(cachedText, text)) return;
        cachedText = text; bytes = Encoding.UTF8.GetBytes(text); positions = new int[text.Length + 1];
        for (var index = 0; index < text.Length;)
        {
            _ = Rune.DecodeFromUtf16(text.AsSpan(index), out var rune, out var count);
            positions[index + count] = positions[index] + rune.Utf8SequenceLength;
            if (count == 2) positions[index + 1] = positions[index];
            index += count;
        }
    }
    public override bool Match(InlineProcessor processor, ref StringSlice slice)
    {
        var start = slice.Start;
        var previous = start == 0 ? '\0' : slice.Text[start - 1];
        if (start > 0 && previous is not (' ' or '\t' or '\n' or '\v' or '\f' or '\r' or '*' or '_' or '~' or '(')) return false;
        var text = slice.Text; var available = slice.End - start + 1;
        if (!prefixes.Any(prefix => text.AsSpan(start, Math.Min(prefix.Length, available)).Equals(prefix, StringComparison.OrdinalIgnoreCase))) return false;
        if (ReferenceEquals(failedText, slice.Text)) return false;
        Cache(slice.Text);
        var position = positions[start];
        var isWww = position + 4 <= bytes.Length && bytes[position] is (byte)'w' or (byte)'W' && bytes[position + 1] is (byte)'w' or (byte)'W' && bytes[position + 2] is (byte)'w' or (byte)'W' && bytes[position + 3] == '.';
        if (isWww && !bytes.AsSpan(position).StartsWith("www."u8)) return false;
        var hostStart = isWww ? position : position + bytes.AsSpan(position).IndexOf("://"u8) + 3;
        if (hostStart >= bytes.Length) return false;
        try
        {
            bool? validDomain = true;
            if (bytes[hostStart] != '[')
            {
                if (!isWww && HostLength(hostStart) == 0) return false;
                validDomain = CheckDomain(hostStart);
                if (validDomain == false) return false;
            }
            using var hostBuffer = Buffer(host);
            var match = hostBuffer.Match(bytes, position, PcreMatchOptions.NoUtfCheck);
            if (!match.Success) return false;
            var matchEnd = match.EndIndex;
            var hasPort = match[2].Success && match[2].Length > 0;
            var end = matchEnd; var depth = 0;
            var expression = processor.Root?.Descendants<LinkDelimiterInline>().Any() == true ? linkTail : tail;
            while (true)
            {
                using var buffer = Buffer(expression);
                var remainder = buffer.Match(bytes, end, PcreMatchOptions.NoUtfCheck);
                if (!remainder.Success) return false;
                end = remainder.EndIndex;
                var closingIndex = expression == tail ? -1 : expression.PatternInfo.GetGroupIndexesByName("closingBracket").FirstOrDefault(-1);
                if (closingIndex < 0 || closingIndex >= remainder.CaptureCount + 1 || !remainder[closingIndex].Success) break;
                foreach (var value in remainder.Value) if (value == '[') depth++;
                if (depth == 0) break;
                depth--; expression = queryTail;
            }
            if (validDomain == true && end == matchEnd && !hasPort && ContinuesHost(matchEnd)) return false;
            end = Trim(position, end);
            if (isWww && end - position <= 4) return false;
            var url = Encoding.UTF8.GetString(bytes.AsSpan(position, end - position));
            var link = new LinkInline { Url = isWww ? defaultProtocol + "://" + url : url, IsAutoLink = true, IsClosed = true };
            link.Span.Start = processor.GetSourcePosition(start, out var line, out var column);
            link.Line = line; link.Column = column;
            slice.Start += url.Length;
            link.Span.End = processor.GetSourcePosition(slice.Start - 1);
            link.AppendChild(new LiteralInline(url)); processor.Inline = link;
            return true;
        }
        catch (PcreMatchException) { failedText = cachedText; return false; }
    }
    private static PcreMatchBuffer8Bit Buffer(PcreRegex8Bit regex) => regex.CreateMatchBuffer(new PcreMatchSettings { MatchLimit = 1_000_000, DepthLimit = 100_000 });
    private static bool Alphanumeric(byte value) => value is >= (byte)'a' and <= (byte)'z' or >= (byte)'A' and <= (byte)'Z' or >= (byte)'0' and <= (byte)'9';
    private int HostLength(int position)
    {
        if (bytes[position] < 128)
        {
            var value = bytes[position];
            return value is 9 or 10 or 12 or 13 or 32 or >= 0x21 and <= 0x2f or >= 0x3a and <= 0x40 or >= 0x5b and <= 0x60 or >= 0x7b and <= 0x7e ? 0 : 1;
        }
        using var buffer = Buffer(UnicodeHost); var match = buffer.Match(bytes, position, PcreMatchOptions.NoUtfCheck); return match.Success ? match.Length : 0;
    }
    private bool ContinuesUrl(int position) => position < bytes.Length && (bytes[position] is (byte)'/' or (byte)'?' or (byte)'#' or (byte)'@' || bytes[position] == ':' && position + 1 < bytes.Length && Alphanumeric(bytes[position + 1]));
    private bool ContinuesHost(int position)
    {
        var start = position;
        while (position < bytes.Length && bytes[position] is (byte)'-' or (byte)'_') position++;
        if (position >= bytes.Length) return false;
        if (position > start && ContinuesUrl(position)) return true;
        if (bytes[position] < 128) return Alphanumeric(bytes[position]);
        using var buffer = Buffer(LetterNumberMark); return buffer.Match(bytes, position, PcreMatchOptions.NoUtfCheck).Success;
    }
    private bool? CheckDomain(int start)
    {
        var dots = 0; var end = start + Math.Max(1, HostLength(start));
        for (; end < bytes.Length; end++)
        {
            if (bytes[end] == '\\' && end + 1 < bytes.Length) end++;
            if (bytes[end] == '.') { if (++dots > 10) return null; }
            else if (bytes[end] is not ((byte)'_' or (byte)'-')) { var length = HostLength(end); if (length == 0) break; end += length - 1; }
        }
        if (!ContinuesUrl(end)) while (end > start + 1 && bytes[end - 1] is (byte)'_' or (byte)'.') end--;
        var underscores = 0; var previous = 0;
        for (var index = start + 1; index < end; index++)
            if (bytes[index] == '_') underscores++; else if (bytes[index] == '.') { previous = underscores; underscores = 0; }
        return previous == 0 && underscores == 0;
    }
    private int Trim(int start, int end)
    {
        var opening = 0; var closing = 0;
        foreach (var value in bytes.AsSpan(start, end - start)) { if (value == '(') opening++; if (value == ')') closing++; }
        while (end > start)
        {
            var value = bytes[end - 1];
            if (value == ')') { if (closing <= opening) break; closing--; end--; }
            else if ("?!.,:*_~'\""u8.Contains(value)) end--;
            else if (value == ';')
            {
                var entity = end - 2; while (entity > start && Alphanumeric(bytes[entity])) entity--;
                end = entity >= start && entity < end - 2 && bytes[entity] == '&' ? entity : end - 1;
            }
            else break;
        }
        return end;
    }
}
