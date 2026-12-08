using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringSquishTests
{
    [Theory]
    [InlineData(" laravel   php  framework ", "laravel php framework")]
    [InlineData("laravel\t\tphp\n\nframework", "laravel php framework")]
    [InlineData("\n            laravel\n            php\n            framework\n        ", "laravel php framework")]
    [InlineData(" \u00a0 laravel \u00a0 php \u00a0 framework \u00a0 ", "laravel php framework")]
    [InlineData("\u00a0  123  \u00a0\u00a0", "123")]
    [InlineData("だ", "だ")]
    [InlineData("ム", "ム")]
    [InlineData("\u00a0  だ  \u00a0\u00a0", "だ")]
    [InlineData("\u00a0  ム  \u00a0\u00a0", "ム")]
    [InlineData("laravelㅤㅤㅤphpㅤframework", "laravel php framework")]
    [InlineData("laravelᅠᅠᅠᅠᅠᅠᅠᅠᅠᅠphpᅠᅠframework", "laravel php framework")]
    [InlineData("\U0001D159a\u200bb\U000E0020", "a\u200bb")]
    public void TrimsEdgesAndCollapsesWhitespace(string value, string expected)
    {
        Assert.Equal(expected, Str.Squish(value));
    }
}
