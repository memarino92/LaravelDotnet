using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayKeyPrefixTests
{
    [Fact]
    public void PrefixesOnlyOuterKeys()
    {
        var source = new Dictionary<string, object?>
        {
            ["id"] = "123", ["data"] = "456", ["list"] = new[] { 1, 2, 3 },
            ["meta"] = new Dictionary<string, object?> { ["key"] = 1 }
        };
        var result = Arr.PrependKeysWith(source, "test.");
        Assert.Equal(new[] { "test.id", "test.data", "test.list", "test.meta" }, result.Keys);
        Assert.Equal("123", result["test.id"]);
        Assert.Equal("456", result["test.data"]);
        Assert.Equal(new object?[] { 1, 2, 3 }, Assert.IsType<object?[]>(result["test.list"]));
        Assert.Equal(1, Assert.IsType<Dictionary<string, object?>>(result["test.meta"])["key"]);
        Assert.Equal(new[] { "k0", "k1" }, Arr.PrependKeysWith(new[] { "a", "b" }, "k").Keys);
    }
}
