using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

// SupportArrTest::testExcept, testOnly, testForget and testPull.
public class ArraySelectionTests
{
    [Fact]
    public void OnlyUsesLiteralKeysAndOriginalOrder()
    {
        var items = new Dictionary<string, object?> { ["name"] = "Desk", ["price"] = 100, ["orders"] = 10, ["a.b"] = 2 };
        Assert.Equal(["name", "price", "a.b"], Arr.Only(items, "a.b", "price", "name", "missing").Keys);
        Assert.Empty(Arr.Only(items));
        Assert.Equal(4, items.Count);
    }

    [Fact]
    public void EachExclusionStartsAtTheRootAndPreservesLiteralDottedKeys()
    {
        var child = new Dictionary<string, object?> { ["c"] = 1, ["e.d"] = "literal" };
        var items = new Dictionary<string, object?>
        {
            ["a"] = new Dictionary<string, object?> { ["b"] = child },
            ["e"] = new Dictionary<string, object?> { ["d"] = 3 }, ["e.d"] = "top"
        };
        var result = Arr.Except(items, "a.b.c", "e.d", "e.d");
        Assert.Empty(Assert.IsType<Dictionary<string, object?>>(result["e"]));
        Assert.False(Arr.Exists(result, "e.d"));
        Assert.Equal("literal", Assert.IsType<Dictionary<string, object?>>(Arr.Get(result, "a.b"))["e.d"]);
        Assert.Equal(1, Arr.Get(items, "a.b.c"));
        Assert.Equal("top", items["e.d"]);
    }

    [Fact]
    public void PullReturnsStoredNullAndForgetDoesNotRenumberNumericKeys()
    {
        var items = new Dictionary<string, object?> { ["cart"] = new object?[] { "first", null, "last" } };
        Assert.Null(Arr.Pull(items, "cart.1", "fallback"));
        Assert.Equal("fallback", Arr.Pull(items, "cart.1", "fallback"));
        Assert.Equal("last", Arr.Get(items, "cart.2"));
        Arr.Forget(items, "cart.missing", "cart.2", "unknown");
        Assert.Equal("first", Arr.Get(items, "cart.0"));
        Assert.False(Arr.Has(items, "cart.2"));
    }
}
