using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayFlattenTests
{
    [Fact]
    public void FlattensNestedAndLazyValuesWithoutKeys()
    {
        static IEnumerable<object?> Lazy() { yield return "#foo"; yield return new object?[] { null, "#bar" }; }
        var items = new Dictionary<string, object?> { ["a"] = Lazy(), ["b"] = new List<string> { "#baz" }, ["c"] = null };
        Assert.Equal(new object?[] { "#foo", null, "#bar", "#baz", null }, Arr.Flatten(items));
        Assert.Equal(new object?[] { "#foo", "#bar" }, Arr.Flatten(new[] { "#foo", "#bar" }));
    }

    [Fact]
    public void FlattensOnlyTheRequestedLevels()
    {
        object[] deepest = ["#baz"];
        object[] middle = ["#bar", deepest];
        object[] items = [new object[] { "#foo", middle }, "#zap"];
        Assert.Equal(new object[] { "#foo", middle, "#zap" }, Arr.Flatten(items, 1));
        Assert.Equal(new object[] { "#foo", "#bar", deepest, "#zap" }, Arr.Flatten(items, 2));
        Assert.Equal(new object[] { "#foo", "#bar", "#baz", "#zap" }, Arr.Flatten(items));
    }
}
