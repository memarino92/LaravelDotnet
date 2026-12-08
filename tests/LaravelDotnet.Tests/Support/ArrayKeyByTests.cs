using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayKeyByTests
{
    [Fact]
    public void IndexesRowsByTheirId()
    {
        Dictionary<string, object?>[] rows = [
            new() { ["id"] = "123", ["data"] = "abc" }, new() { ["id"] = "345", ["data"] = "def" },
            new() { ["id"] = "498", ["data"] = "hgi" }
        ];
        var result = Arr.KeyBy(rows, "id");
        Assert.Equal(new[] { "123", "345", "498" }, result.Keys);
        foreach (var row in rows)
            Assert.Equal(row, Assert.IsType<Dictionary<string, object?>>(result[(string)row["id"]!]));
    }

    [Fact]
    public void NestedKeysAndSelectorsKeepTheLastRowAtEachKey()
    {
        var rows = new[] { new { meta = new { id = 4 }, name = "first" }, new { meta = new { id = 4 }, name = "last" } };
        Assert.Same(rows[1], Assert.Single(Arr.KeyBy(rows, "meta.id")).Value);
        Assert.Same(rows[1], Arr.KeyBy(rows, "missing")[""]);
        Assert.Same(rows[0], Arr.KeyBy(rows, (_, key) => "row" + key)["row0"]);
    }
}
