using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringSwapTests
{
    [Fact]
    public void SwapsLiteralKeywords()
    {
        Assert.Equal("PHP 8 is fantastic", Str.Swap(new Dictionary<string, string>
            { ["PHP"] = "PHP 8", ["awesome"] = "fantastic" }, "PHP is awesome"));
        Assert.Equal("foo bar baz", Str.Swap(new Dictionary<string, string> { ["ⓐⓑ"] = "baz" }, "foo bar ⓐⓑ"));
    }

    [Fact]
    public void PrefersLongestMatchAndNeverRevisitsReplacements()
    {
        var replacements = new Dictionary<string, string> { ["a"] = "b", ["ab"] = "a", ["b"] = "", [""] = "unused" };
        Assert.Equal("ab", Str.Swap(replacements, "aba"));
        Assert.Equal("", Str.Swap(replacements, "b"));
    }
}
