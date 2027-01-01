using System.Text;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>Symfony-compatible command-line tokenization; this does not execute a shell.</summary>
public static class ConsoleCommandLine
{
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    public static IReadOnlyList<string> Tokenize(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return TokenizeUtf8(Utf8.GetBytes(input)).Select(Utf8.GetString).ToArray();
    }

    public static IReadOnlyList<byte[]> TokenizeUtf8(ReadOnlySpan<byte> input)
    {
        var tokens = new List<byte[]>(); List<byte>? token = null; var cursor = 0;
        while (cursor < input.Length)
        {
            var value = input[cursor];
            if (value == '\\')
            {
                token ??= []; cursor++;
                if (cursor < input.Length) token.Add(input[cursor++]);
                continue;
            }
            if (Space(value))
            {
                if (token is not null) { tokens.Add(token.ToArray()); token = null; }
                do { cursor++; } while (cursor < input.Length && Space(input[cursor]));
                continue;
            }
            var prefix = cursor;
            while (prefix < input.Length && !Space(input[prefix]) && input[prefix] is not ((byte)'=') and not ((byte)'\'') and not ((byte)'"') and not ((byte)'\\')) prefix++;
            if (prefix > cursor)
            {
                var quote = prefix < input.Length && input[prefix] == '=' ? prefix + 1 : prefix;
                if (QuoteEnd(input, quote) is var end && end >= 0)
                {
                    token ??= []; Add(token, input[cursor..quote]);
                    var joined = new List<byte>();
                    do { Add(joined, input[(quote + 1)..end]); quote = end + 1; end = QuoteEnd(input, quote); } while (end >= 0);
                    Add(token, Unescape(joined.ToArray())); cursor = quote; continue;
                }
                token ??= []; Add(token, input[cursor..prefix]); cursor = prefix; continue;
            }
            var closing = QuoteEnd(input, cursor);
            token ??= [];
            if (closing >= 0) { Add(token, Unescape(input[(cursor + 1)..closing])); cursor = closing + 1; }
            else token.Add(input[cursor++]);
        }
        if (token is not null) tokens.Add(token.ToArray());
        return tokens;
    }

    private static int QuoteEnd(ReadOnlySpan<byte> input, int cursor)
    {
        if (cursor >= input.Length || input[cursor] is not ((byte)'\'') and not ((byte)'"')) return -1;
        var quote = input[cursor++];
        while (cursor < input.Length)
        {
            if (input[cursor] == quote) return cursor;
            if (input[cursor] == '\\')
            {
                if (++cursor >= input.Length || input[cursor] == '\n') return -1;
            }
            cursor++;
        }
        return -1;
    }
    private static byte[] Unescape(ReadOnlySpan<byte> value)
    {
        var output = new List<byte>();
        for (var index = 0; index < value.Length; index++)
        {
            var current = value[index];
            if (current != '\\' || index + 1 == value.Length) { output.Add(current); continue; }
            current = value[++index];
            if (current is >= (byte)'0' and <= (byte)'7')
            {
                var number = current - '0'; var length = 1;
                while (length < 3 && index + 1 < value.Length && value[index + 1] is >= (byte)'0' and <= (byte)'7') { number = number * 8 + value[++index] - '0'; length++; }
                output.Add((byte)(number & 255)); continue;
            }
            if (current == 'x' && index + 1 < value.Length && Hex(value[index + 1]) >= 0)
            {
                var number = Hex(value[++index]);
                if (index + 1 < value.Length && Hex(value[index + 1]) >= 0) number = number * 16 + Hex(value[++index]);
                output.Add((byte)number); continue;
            }
            output.Add(current switch { (byte)'a' => 7, (byte)'b' => 8, (byte)'f' => 12, (byte)'n' => 10, (byte)'r' => 13, (byte)'t' => 9, (byte)'v' => 11, _ => current });
        }
        return output.ToArray();
    }
    private static int Hex(byte value) => value is >= (byte)'0' and <= (byte)'9' ? value - '0' : value is >= (byte)'a' and <= (byte)'f' ? value - 'a' + 10 : value is >= (byte)'A' and <= (byte)'F' ? value - 'A' + 10 : -1;
    private static bool Space(byte value) => value is (byte)' ' or >= 9 and <= 13;
    private static void Add(List<byte> target, ReadOnlySpan<byte> values) { foreach (var value in values) target.Add(value); }
}
