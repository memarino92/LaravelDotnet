using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayShapeTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(true, "0", "1")]
    [InlineData(false, "a", "0")]
    [InlineData(false, "1", "0")]
    [InlineData(false, "1", "2")]
    [InlineData(false, "0", "bar")]
    [InlineData(false, "0", "2")]
    [InlineData(false, "foo", "baz")]
    [InlineData(false, "-1")]
    [InlineData(false, "-1", "0")]
    [InlineData(false, "00", "1")]
    public void ChecksKeysInIterationOrder(bool expected, params string[] keys)
    {
        var map = keys.ToDictionary(key => key, key => (object?)key);
        Assert.Equal(expected, Arr.IsList(map));
        Assert.Equal(!expected, Arr.IsAssoc(map));
    }

    [Fact]
    public void IndexedListsDoNotDependOnValueTypes()
    {
        Assert.True(Arr.IsList(Array.Empty<int>()));
        Assert.True(Arr.IsList(new object[] { "foo", 2, 3 }));
        Assert.False(Arr.IsAssoc(new[] { 1, 2, 3 }));
    }
}
