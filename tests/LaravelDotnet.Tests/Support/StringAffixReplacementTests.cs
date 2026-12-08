using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringAffixReplacementTests
{
    [Theory]
    [InlineData("bar", "qux", "foobar foobar", "foobar foobar")]
    [InlineData("bar?", "qux?", "foo/bar? foo/bar?", "foo/bar? foo/bar?")]
    [InlineData("foo", "qux", "foobar foobar", "quxbar foobar")]
    [InlineData("foo/bar?", "qux?", "foo/bar? foo/bar?", "qux? foo/bar?")]
    [InlineData("foo", "", "foobar foobar", "bar foobar")]
    [InlineData(0, "1", "0", "1")]
    [InlineData("Jö", "xxx", "Jönköping Malmö", "xxxnköping Malmö")]
    [InlineData("", "yyy", "Jönköping Malmö", "Jönköping Malmö")]
    public void ReplaceStart(object search, string replacement, string subject, string expected) =>
        Assert.Equal(expected, Str.ReplaceStart(search, replacement, subject));

    [Theory]
    [InlineData("bar", "qux", "foobar foobar", "foobar fooqux")]
    [InlineData("bar?", "qux?", "foo/bar? foo/bar?", "foo/bar? foo/qux?")]
    [InlineData("bar", "", "foobar foobar", "foobar foo")]
    [InlineData("xxx", "yyy", "foobar foobar", "foobar foobar")]
    [InlineData("", "yyy", "foobar foobar", "foobar foobar")]
    [InlineData("xxx", "yyy", "fooxxx foobar", "fooxxx foobar")]
    [InlineData("ö", "xxx", "Malmö Jönköping", "Malmö Jönköping")]
    [InlineData("öping", "yyy", "Malmö Jönköping", "Malmö Jönkyyy")]
    public void ReplaceEnd(object search, string replacement, string subject, string expected) =>
        Assert.Equal(expected, Str.ReplaceEnd(search, replacement, subject));
}
