using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayWrapTests
{
    [Theory]
    [InlineData("a")]
    [InlineData("")]
    [InlineData(false)]
    [InlineData(0)]
    public void ScalarAndSingletonArrayHaveTheSameEntries(object value)
    {
        Assert.Equal(value, Arr.Wrap(value)["0"]);
        Assert.Equal(Arr.Wrap(value), Arr.Wrap(new[] { value }));
    }

    [Fact]
    public void DistinguishesNullFromArraysContainingNull()
    {
        Assert.Empty(Arr.Wrap(null));
        Assert.Null(Assert.Single(Arr.Wrap(new object?[1])).Value);
        Assert.Equal(new object?[2], Arr.Wrap(new object?[2]).Values);
    }

    [Fact]
    public void PreservesNamedKeysAndObjectIdentity()
    {
        var item = new { value = "a" };
        Assert.Same(item, Arr.Wrap(item)["0"]);
        Assert.Same(item, Arr.Wrap(new Dictionary<string, object?> { ["name"] = item })["name"]);
    }
}
