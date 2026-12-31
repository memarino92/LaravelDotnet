namespace LaravelDotnet.Support;

public partial class Stringable
{
    public Stringable Slug(ReadOnlySpan<byte> separator, string? language = "en", object? dictionary = null) => New(Str.SlugUtf8(value, separator, language, dictionary));
}
