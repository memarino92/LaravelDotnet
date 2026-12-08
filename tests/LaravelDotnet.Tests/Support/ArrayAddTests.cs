using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayAddTests
{
    [Theory]
    [InlineData("surname", "Mövsümov")]
    [InlineData("developer.name", "Ferid")]
    [InlineData("1", "hAz")]
    [InlineData("1.1", "hAz")]
    public void AddsMissingPaths(string path, string value)
    {
        var added = Arr.Add(Array.Empty<object>(), path, value);
        Assert.Equal(value, Arr.Get(added, path));
        if (path.Contains('.')) Assert.False(added.ContainsKey(path));
    }

    [Fact]
    public void AddsToCopyAndPreservesExistingNonNullValues()
    {
        var category = new Dictionary<string, object?> { ["type"] = "Table", ["price"] = null };
        var items = new Dictionary<string, object?> { ["name"] = "Desk", ["category"] = category };
        var added = Arr.Add(items, "price", 100);
        Assert.Equal(new object?[] { "Desk", 100 }, new[] { added["name"], added["price"] });
        Assert.False(items.ContainsKey("price"));
        Assert.Equal("Desk", Arr.Add(items, "name", "Chair")["name"]);
        Assert.Equal("Table", Arr.Get(Arr.Add(items, "category.type", "Chair"), "category.type"));
        Assert.Equal(100, Arr.Get(Arr.Add(items, "category.price", 100), "category.price"));
        Assert.Null(category["price"]);
    }
}
