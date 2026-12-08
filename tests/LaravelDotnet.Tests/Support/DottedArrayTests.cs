using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

// SupportArrTest::testDot, testDotWithDepth, testUndot.
public class DottedArrayTests
{
    [Fact]
    public void DotFlattensListsAndMapsAndPreservesEmptyLeaves()
    {
        var address = new Dictionary<string, string> { ["city"] = "Dallas" };
        var user = new Dictionary<string, object?> { ["address"] = address, ["languages"] = new[] { "PHP", "C#" }, ["empty"] = Array.Empty<int>() };
        var root = new Dictionary<string, object?> { ["user"] = user };
        var flat = Arr.Dot(root);
        Assert.Equal(["user.address.city", "user.languages.0", "user.languages.1", "user.empty"], flat.Keys);
        Assert.Equal("Dallas", flat["user.address.city"]);
        Assert.Equal("C#", flat["user.languages.1"]);
        Assert.Empty(Assert.IsType<int[]>(flat["user.empty"]));
        Assert.Same(address, Arr.Dot(root, "prefix.", 1)["prefix.user.address"]);
        Assert.Same(user, Arr.Dot(root, depth: 0)["user"]);
        Assert.Empty(Arr.Dot(Array.Empty<object>()));
    }

    [Fact]
    public void UndotExpandsContiguousAndSparseKeysWithoutEditingTheInput()
    {
        var original = new Dictionary<string, object?> { ["prior"] = true };
        var flat = new Dictionary<string, object?>
        {
            ["user"] = original, ["user.name"] = "Taylor", ["user.languages.0"] = "PHP",
            ["user.languages.1"] = "C#", ["sparse.10"] = 100, ["scalar"] = 3, ["scalar.key"] = null
        };
        var expanded = Arr.Undot(flat);
        Assert.Equal(["PHP", "C#"], Assert.IsType<object?[]>(Arr.Get(expanded, "user.languages")));
        Assert.Equal(100, Arr.Get(expanded, "sparse.10"));
        Assert.Equal(true, Arr.Get(expanded, "user.prior"));
        Assert.True(Arr.Has(expanded, "scalar.key"));
        Assert.False(original.ContainsKey("name"));
        Assert.Equal("Taylor", Arr.Dot(expanded)["user.name"]);
    }
}
