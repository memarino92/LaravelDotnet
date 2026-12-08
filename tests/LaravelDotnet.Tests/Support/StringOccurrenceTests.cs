using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringOccurrenceTests
{
    [Theory]
    [InlineData("bar", "qux", "foobar foobar", "fooqux foobar", "foobar fooqux")]
    [InlineData("bar?", "qux?", "foo/bar? foo/bar?", "foo/qux? foo/bar?", "foo/bar? foo/qux?")]
    [InlineData("bar", "", "foobar foobar", "foo foobar", "foobar foo")]
    [InlineData("xxx", "yyy", "foobar foobar", "foobar foobar", "foobar foobar")]
    [InlineData("", "yyy", "foobar foobar", "foobar foobar", "foobar foobar")]
    [InlineData(0, "1", "0", "1", "1")]
    [InlineData("ö", "xxx", "Jönköping Malmö", "Jxxxnköping Malmö", "Jönköping Malmxxx")]
    [InlineData("ö", "xxx", "Malmö Jönköping", "Malmxxx Jönköping", "Malmö Jönkxxxping")]
    [InlineData("", "yyy", "Jönköping Malmö", "Jönköping Malmö", "Jönköping Malmö")]
    [InlineData("", "yyy", "Malmö Jönköping", "Malmö Jönköping", "Malmö Jönköping")]
    public void ReplacesExactlyOneLiteralMatch(object search, string replacement, string subject, string first, string last)
    {
        Assert.Equal(first, Str.ReplaceFirst(search, replacement, subject));
        Assert.Equal(last, Str.ReplaceLast(search, replacement, subject));
    }
}
