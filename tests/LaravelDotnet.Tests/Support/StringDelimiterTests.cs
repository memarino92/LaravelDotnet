using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

// Cases from SupportStrTest in the pinned Laravel release.
public class StringDelimiterTests
{
    [Theory]
    [InlineData("hannah", "nah", "han")]
    [InlineData("hannah", "n", "ha")]
    [InlineData("ééé hannah", "han", "ééé ")]
    [InlineData("hannah", "xxxx", "hannah")]
    [InlineData("hannah", "", "hannah")]
    [InlineData("han0nah", "0", "han")]
    [InlineData("han0nah", 0, "han")]
    [InlineData("han2nah", 2, "han")]
    [InlineData("", "", "")]
    [InlineData("", "a", "")]
    [InlineData("a", "a", "")]
    [InlineData("foo@bar.com", "@", "foo")]
    [InlineData("foo@@bar.com", "@", "foo")]
    [InlineData("@foo@bar.com", "@", "")]
    public void Before(string subject, object delimiter, string expected) =>
        Assert.Equal(expected, delimiter is int number ? Str.Before(subject, number) : Str.Before(subject, (string)delimiter));

    [Theory]
    [InlineData("yvette", "tte", "yve")]
    [InlineData("yvette", "t", "yvet")]
    [InlineData("ééé yvette", "yve", "ééé ")]
    [InlineData("yvette", "yve", "")]
    [InlineData("yvette", "xxxx", "yvette")]
    [InlineData("yvette", "", "yvette")]
    [InlineData("yv0et0te", "0", "yv0et")]
    [InlineData("yv0et0te", 0, "yv0et")]
    [InlineData("yv2et2te", 2, "yv2et")]
    [InlineData("", "test", "")]
    [InlineData("yvette", "yvette", "")]
    [InlineData("laravel framework", " ", "laravel")]
    [InlineData("yvette\tyv0et0te", "\t", "yvette")]
    public void BeforeLast(string subject, object delimiter, string expected) =>
        Assert.Equal(expected, delimiter is int number ? Str.BeforeLast(subject, number) : Str.BeforeLast(subject, (string)delimiter));

    [Theory]
    [InlineData("hannah", "han", "nah")]
    [InlineData("hannah", "n", "nah")]
    [InlineData("ééé hannah", "han", "nah")]
    [InlineData("hannah", "xxxx", "hannah")]
    [InlineData("hannah", "", "hannah")]
    [InlineData("han0nah", "0", "nah")]
    [InlineData("han0nah", 0, "nah")]
    [InlineData("han2nah", 2, "nah")]
    public void After(string subject, object delimiter, string expected) =>
        Assert.Equal(expected, delimiter is int number ? Str.After(subject, number) : Str.After(subject, (string)delimiter));

    [Theory]
    [InlineData("yvette", "yve", "tte")]
    [InlineData("yvette", "t", "e")]
    [InlineData("ééé yvette", "t", "e")]
    [InlineData("yvette", "tte", "")]
    [InlineData("yvette", "xxxx", "yvette")]
    [InlineData("yvette", "", "yvette")]
    [InlineData("yv0et0te", "0", "te")]
    [InlineData("yv0et0te", 0, "te")]
    [InlineData("yv2et2te", 2, "te")]
    [InlineData("----foo", "---", "foo")]
    [InlineData("café au café", "café", "")]
    [InlineData("こんにちは世界こんにちは", "こんにちは", "")]
    public void AfterLast(string subject, object delimiter, string expected) =>
        Assert.Equal(expected, delimiter is int number ? Str.AfterLast(subject, number) : Str.AfterLast(subject, (string)delimiter));
}
