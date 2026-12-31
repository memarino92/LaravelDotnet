namespace LaravelDotnet.Support;

public partial class Stringable
{
    public IReadOnlyList<byte[]> MatchAllUtf8(string pattern) => Str.MatchAllUtf8(pattern, value);
}
