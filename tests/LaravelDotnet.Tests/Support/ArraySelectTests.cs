using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArraySelectTests
{
    [Fact]
    public void ProjectsRequestedFieldsAcrossRows()
    {
        Dictionary<string, object?>[] data = [
            new() { ["name"] = "Taylor", ["role"] = "Developer", ["age"] = 1 },
            new() { ["name"] = "Abigail", ["role"] = "Infrastructure", ["age"] = 2 }];
        var rows = Arr.Select(data, "name", "age");
        Assert.Equal(new Dictionary<string, object?> { ["name"] = "Taylor", ["age"] = 1 }, rows["0"]);
        Assert.Equal(new Dictionary<string, object?> { ["name"] = "Abigail", ["age"] = 2 }, rows["1"]);
        Assert.Equal(new object?[] { "Taylor", "Abigail" }, Arr.Select(data, "name").Values.Select(row => Assert.Single(row).Value));
        Assert.All(Arr.Select(data, "missing").Values, row => Assert.Empty(row));
        Assert.All(Arr.Select(data, null).Values, row => Assert.Empty(row));
    }

    [Fact]
    public void PreservesDictionaryNullsAndOmitsNullObjectProperties()
    {
        var data = new Dictionary<string, object?> {
            ["map"] = new Dictionary<string, object?> { ["name"] = null },
            ["record"] = new { name = (string?)null, age = 2 } };
        var rows = Arr.Select(data, "name", "age");
        Assert.Null(rows["map"]["name"]);
        Assert.Equal(KeyValuePair.Create<string, object?>("age", 2), Assert.Single(rows["record"]));
    }
}
