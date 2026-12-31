using System.Collections;

namespace LaravelDotnet.Support;

public partial class Stringable
{
    public HtmlString ToHtmlString() => new(Text);
    public Stringable StripTags(object? allowedTags = null) => New(PhpMarkupText.Strip(value, AllowedTagBytes(allowedTags)));
    private static byte[]? AllowedTagBytes(object? tags)
    {
        if (tags is null) return null;
        if (tags is IEnumerable sequence and not string and not byte[])
        {
            using var buffer = new MemoryStream();
            foreach (var entry in Arr.IterableEntries(sequence))
            {
                buffer.WriteByte((byte)'<');
                buffer.Write(Str.RegexValueBytes(entry.Value));
                buffer.WriteByte((byte)'>');
            }
            return buffer.Length == 0 ? null : buffer.ToArray();
        }
        return Str.RegexValueBytes(tags);
    }
}
