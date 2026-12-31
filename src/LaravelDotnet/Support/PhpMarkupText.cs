using System.Text;

namespace LaravelDotnet.Support;

/// <summary>PHP tag-removal state machine shared by fluent strings and word limits.</summary>
// PHP 8.4.29 php_strip_tags_ex; see LICENSE.php.md.
internal static class PhpMarkupText
{
    private enum Mode { Text, Tag, Declaration, Comment, Instruction }
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    internal static string Strip(string value) => Utf8.GetString(Strip(Utf8.GetBytes(value), null));
    internal static byte[] Strip(ReadOnlySpan<byte> value, byte[]? allowed)
    {
        using var output = new MemoryStream(value.Length);
        using var tag = new MemoryStream();
        if (allowed is not null)
        {
            allowed = (byte[])allowed.Clone();
            for (var index = 0; index < allowed.Length; index++) allowed[index] = Fold(allowed[index]);
            var end = allowed.AsSpan().IndexOf((byte)0);
            if (end >= 0) allowed = allowed[..end];
        }
        var mode = Mode.Text;
        var depth = 0;
        var parentheses = 0;
        var quote = '\0';
        var instructionToken = '\0';
        var xml = false;
        for (var index = 0; index < value.Length; index++)
        {
            var character = (char)value[index];
            var previous = index > 0 ? (char)value[index - 1] : '\0';
            var nextIsSpace = index + 1 < value.Length && IsSpace(value[index + 1]);
            if (mode == Mode.Text)
            {
                if (character == '\0') continue;
                if (character == '<' && !nextIsSpace)
                {
                    mode = Mode.Tag;
                    instructionToken = '<';
                    if (allowed is not null) tag.WriteByte((byte)'<');
                }
                else if (character == '>' && depth > 0) depth--;
                else output.WriteByte((byte)character);
            }
            else if (mode == Mode.Comment)
            {
                if (character == '>' && quote == 0 && index >= 2 && previous == '-' && value[index - 2] == '-') { mode = Mode.Text; tag.SetLength(0); }
            }
            else if (mode == Mode.Tag)
            {
                if (character == '<')
                {
                    if (quote == 0 && !nextIsSpace) depth++;
                    else if (quote == 0 && allowed is not null) tag.WriteByte((byte)'<');
                }
                else if (character == '>')
                {
                    if (depth > 0) depth--;
                    else if (quote == 0 && (!xml || previous != '-'))
                    {
                        mode = Mode.Text;
                        xml = false;
                        instructionToken = '>';
                        if (allowed is not null)
                        {
                            tag.WriteByte((byte)'>');
                            var bytes = tag.ToArray();
                            if (Allowed(bytes, allowed)) output.Write(bytes);
                            tag.SetLength(0);
                        }
                    }
                }
                else if (character is '\'' or '"') { ToggleQuote(ref quote, character); if (allowed is not null) tag.WriteByte((byte)character); }
                else if (character == '!' && previous == '<') { mode = Mode.Declaration; instructionToken = '!'; }
                else if (character == '?' && previous == '<') { mode = Mode.Instruction; parentheses = 0; }
                else if (allowed is not null && character != 0) tag.WriteByte((byte)character);
            }
            else if (mode == Mode.Declaration)
            {
                if (character == '>')
                {
                    if (depth > 0) depth--;
                    else if (quote == 0) { mode = Mode.Text; tag.SetLength(0); }
                }
                else if (character is '\'' or '"' && previous != '\\') ToggleQuote(ref quote, character);
                else if (character == '-' && index >= 2 && previous == '-' && value[index - 2] == '!') mode = Mode.Comment;
                else if (character is 'e' or 'E' && index > 6 && AsciiEquals(value.Slice(index - 6, 7), "doctype"u8)) mode = Mode.Tag;
            }
            else
            {
                if (character is '(' or ')' && instructionToken is not ('\'' or '"'))
                {
                    parentheses += character == '(' ? 1 : -1;
                    instructionToken = character;
                }
                else if (character == '>')
                {
                    if (depth > 0) depth--;
                    else if (quote == 0 && parentheses == 0 && instructionToken != '"' && previous == '?') { mode = Mode.Text; tag.SetLength(0); }
                }
                else if (character is '\'' or '"' && previous != '\\')
                {
                    instructionToken = instructionToken == character ? '\0' : instructionToken == '\\' ? instructionToken : character;
                    ToggleQuote(ref quote, character);
                }
                else if (character is 'l' or 'L' && index > 4 && AsciiEquals(value.Slice(index - 4, 5), "<?xml"u8)) { mode = Mode.Tag; xml = true; }
            }
        }
        return output.ToArray();
    }
    private static bool IsSpace(byte value) => IsSpace((char)value);
    private static bool IsSpace(char value) => value is ' ' or '\t' or '\r' or '\n' or '\v' or '\f';
    private static void ToggleQuote(ref char quote, char value) { if (quote == 0 || quote == value) quote = quote == 0 ? value : '\0'; }
    private static byte Fold(byte value) => value is >= (byte)'A' and <= (byte)'Z' ? (byte)(value + 32) : value;
    private static bool AsciiEquals(ReadOnlySpan<byte> value, ReadOnlySpan<byte> expected)
    {
        for (var index = 0; index < value.Length; index++) if (Fold(value[index]) != expected[index]) return false;
        return true;
    }
    private static bool Allowed(byte[] tag, ReadOnlySpan<byte> allowed)
    {
        using var normalized = new MemoryStream();
        var started = false;
        for (var index = 0; index < tag.Length; index++)
        {
            var character = Fold(tag[index]);
            if (character == '>') break;
            if (character == '<') { normalized.WriteByte(character); continue; }
            if (IsSpace(character)) { if (started) break; continue; }
            started = true;
            if (character != '/' || (index == 0 || tag[index - 1] != '<') && (index + 1 == tag.Length || tag[index + 1] != '>')) normalized.WriteByte(character);
        }
        normalized.WriteByte((byte)'>');
        return allowed.IndexOf(normalized.ToArray()) >= 0;
    }

}
