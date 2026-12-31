namespace LaravelDotnet.Support;

public static partial class Str
{
    public static int WordCount(string value, string? characters = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        return WordCount(StrictUtf8.GetBytes(value), characters is null ? [] : StrictUtf8.GetBytes(characters));
    }

    public static int WordCount(ReadOnlySpan<byte> value, ReadOnlySpan<byte> characters = default)
    {
        if (value.IsEmpty) return 0;
        Span<bool> allowed = stackalloc bool[256];
        PhpByteCharacterSet.Fill(characters, allowed);
        var first = 0;
        var end = value.Length;
        if (value[0] is (byte)'\'' or (byte)'-' && !allowed[value[0]]) first++;
        if (value[^1] == '-' && !allowed['-']) end--;
        var words = 0;
        var inWord = false;
        for (var index = first; index < end; index++)
        {
            var current = value[index];
            var letter = current is >= (byte)'a' and <= (byte)'z' or >= (byte)'A' and <= (byte)'Z';
            var matches = letter || allowed[current] || current is (byte)'\'' or (byte)'-';
            if (matches && !inWord) words++;
            inWord = matches;
        }
        return words;
    }
}
