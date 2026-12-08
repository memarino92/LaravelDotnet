using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayCollapseTests
{
    [Fact]
    public void MergesArraysAndLazyCollectionsInOrder()
    {
        Assert.Equal(new[] { "foo", "bar", "baz" },
            Arr.Collapse(new[] { new[] { "foo", "bar" }, new[] { "baz" } }).Values);
        Assert.Empty(Arr.Collapse(new int[][] { [], [], [] }));
        object[] rows = { Array.Empty<int>(), new[] { 1 }, Enumerable.Range(2, 2),
            new List<string> { "foo", "bar" }, Array.Empty<int>(), new[] { "baz", "boom" } };
        Assert.Equal(new object[] { 1, 2, 3, "foo", "bar", "baz", "boom" }, Arr.Collapse(rows).Values);
    }

    [Fact]
    public void ReindexesNumericKeysAndOverwritesRepeatedStringKeys()
    {
        var rows = new object?[]
        {
            new Dictionary<string, object?> { ["-8"] = "first", ["name"] = "before" },
            null, "skip", 1,
            new Dictionary<string, object?> { ["name"] = "after", ["05"] = "literal", ["8"] = new[] { 9 } }
        };
        var result = Arr.Collapse(rows);
        Assert.Equal(new[] { "0", "name", "05", "1" }, result.Keys);
        Assert.Equal("first", result["0"]);
        Assert.Equal("after", result["name"]);
        Assert.Equal("literal", result["05"]);
        Assert.Equal(new object?[] { 9 }, Assert.IsType<object?[]>(result["1"]));
    }
}
