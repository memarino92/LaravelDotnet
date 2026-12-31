namespace LaravelDotnet.Support;

public partial class Stringable
{
    public Stringable Transliterate(ReadOnlySpan<byte> unknown, bool strict = false) => New(Str.TransliterateUtf8(value, unknown.ToArray(), strict));
}
