using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayDivideTests
{
    // SupportArrTest::testDivide.
    [Fact]
    public void SeparatesKeysAndValuesInSourceOrder()
    {
        var (emptyKeys, emptyValues) = Arr.Divide(Array.Empty<string>());
        Assert.Empty(emptyKeys);
        Assert.Empty(emptyValues);
        var items = new Dictionary<string, object?> { ["name"] = "Desk" };
        var single = Arr.Divide(items);
        Assert.Equal("name", Assert.Single(single.Keys));
        Assert.Equal("Desk", Assert.Single(single.Values));
        items["price"] = 100;
        items["available"] = true;
        var (keys, values) = Arr.Divide(items);
        Assert.Equal(new[] { "name", "price", "available" }, keys);
        Assert.Equal(new object?[] { "Desk", 100, true }, values);
    }

    [Fact]
    public void KeepsNestedCollectionsAndCanonicalListKeys()
    {
        var nested = new Dictionary<string, object?> { ["one"] = 1, ["2"] = "second" };
        var (keys, values) = Arr.Divide(new object?[] { nested, "one" });
        Assert.Equal(new[] { "0", "1" }, keys);
        Assert.Equal(nested, Assert.IsType<Dictionary<string, object?>>(values[0]));
        Assert.Equal("one", values[1]);
        var named = Arr.Divide(new Dictionary<string, object?> { [""] = nested, ["1"] = null });
        Assert.Equal(new[] { "", "1" }, named.Keys);
        Assert.Equal(nested, Assert.IsType<Dictionary<string, object?>>(named.Values[0]));
        Assert.Null(named.Values[1]);
    }
}
