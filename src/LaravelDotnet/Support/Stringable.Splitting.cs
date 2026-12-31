namespace LaravelDotnet.Support;

[Flags]
public enum StringSplitFlags
{
    None = 0,
    NoEmpty = 1,
    DelimiterCapture = 2,
    OffsetCapture = 4
}

public sealed record StringSplitSegment(string Value, int Offset);
public sealed record ByteStringSplitSegment(byte[] Value, int Offset);

public partial class Stringable
{
    public Collection Explode(string delimiter, int limit = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(delimiter);
        return new Collection(ExplodeUtf8(Utf8.GetBytes(delimiter), limit).Select(bytes => Utf8.GetString(bytes)));
    }

    public IReadOnlyList<byte[]> ExplodeUtf8(ReadOnlySpan<byte> delimiter, int limit = int.MaxValue)
    {
        if (delimiter.IsEmpty) throw new ArgumentException("The delimiter cannot be empty.", nameof(delimiter));
        var result = new List<byte[]>();
        var source = value.AsSpan();
        var offset = 0;
        var maximum = limit > 0 ? limit : limit == 0 ? 1 : int.MaxValue;
        while (result.Count < maximum - 1)
        {
            var index = source[offset..].IndexOf(delimiter);
            if (index < 0) break;
            result.Add(source.Slice(offset, index).ToArray());
            offset += index + delimiter.Length;
        }
        result.Add(source[offset..].ToArray());
        if (limit < 0)
        {
            var kept = (int)Math.Max(0, result.Count + (long)limit);
            result.RemoveRange(kept, result.Count - kept);
        }
        return result;
    }

    public Collection Split(long length) => new(ChunkUtf8(length).Select(bytes => Utf8.GetString(bytes)));

    public IReadOnlyList<byte[]> ChunkUtf8(long length)
    {
        if (length <= 0 || length > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(length), "Chunk length must be a positive 32-bit integer.");
        var result = new List<byte[]>();
        var offset = 0;
        while (offset < value.Length)
        {
            var start = offset;
            for (long count = 0; count < length && offset < value.Length; count++)
            {
                var width = value[offset] switch { >= 0xc2 and <= 0xdf => 2, >= 0xe0 and <= 0xef => 3, >= 0xf0 and <= 0xf4 => 4, _ => 1 };
                offset += Math.Min(width, value.Length - offset);
            }
            result.Add(value.AsSpan(start, offset - start).ToArray());
        }
        return result;
    }

    public Collection Split(string pattern, int limit = -1, StringSplitFlags flags = StringSplitFlags.None)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        if (ChunkLength(pattern) is { } length) return Split(length);
        var parts = SplitUtf8(pattern, limit, flags);
        return new Collection(parts.Select(part => flags.HasFlag(StringSplitFlags.OffsetCapture)
            ? (object)new StringSplitSegment(Utf8.GetString(part.Value), part.Offset)
            : Utf8.GetString(part.Value)));
    }

    public IReadOnlyList<ByteStringSplitSegment> SplitUtf8(string pattern, int limit = -1, StringSplitFlags flags = StringSplitFlags.None)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        if (ChunkLength(pattern) is { } length)
        {
            var offset = 0;
            return ChunkUtf8(length).Select(bytes =>
            {
                var part = new ByteStringSplitSegment(bytes, offset);
                offset += bytes.Length;
                return part;
            }).ToArray();
        }
        return PhpRegex.Split(pattern, value, limit, flags);
    }

    private static long? ChunkLength(string pattern)
    {
        var text = PhpNumber.TrimFilter(pattern);
        if (!PhpNumber.IsFilterInteger(text)) return null;
        var length = long.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        if (length <= 0 || length > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(pattern), "Chunk length must be a positive 32-bit integer.");
        return length;
    }
}
