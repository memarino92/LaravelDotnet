using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

// SupportArrTest::testExists, testGet, testHas, testHasAny.
public class ArrTests
{
    [Theory]
    [InlineData(true, "name")]
    [InlineData(true, "age")]
    [InlineData(true, "city")]
    [InlineData(false, "age", "car")]
    [InlineData(false, "city", "some")]
    [InlineData(true, "name", "age", "city")]
    [InlineData(false, "name", "age", "city", "country")]
    [InlineData(true, "user.name")]
    [InlineData(false, "user.age")]
    [InlineData(false, "foo", "bar", "baz", "bar")]
    [InlineData(false)]
    public void HasAllRequiresEveryRequestedPath(bool expected, params string[] keys)
    {
        var fields = new Dictionary<string, object?>
        {
            ["name"] = "Taylor", ["age"] = "", ["city"] = null,
            ["user"] = new Dictionary<string, object?> { ["name"] = "Taylor" }
        };
        Assert.Equal(expected, Arr.HasAll(fields, keys));
    }

    [Fact]
    public void LiteralRootKeysWinAndPresentNullSkipsTheFallback()
    {
        var values = new Dictionary<string, object?>
        {
            ["app.name"] = "literal", ["app"] = new Dictionary<string, object?> { ["name"] = "nested", ["debug"] = null }
        };
        Assert.Same(values, Arr.Get(values, null));
        Assert.Equal("literal", Arr.Get(values, "app.name"));
        Assert.False(Arr.Exists(values, "app.debug"));
        Assert.True(Arr.Has(values, "app.debug", "app.name"));
        Assert.Null(Arr.GetOrElse(values, "app.debug", () => throw new InvalidOperationException()));
        Assert.Equal(7, Arr.GetOrElse(values, "app.missing", () => 7));
        Assert.False(Arr.Has(values));
        Assert.False(Arr.HasAny(values));
        Assert.True(Arr.HasAny(values, "missing", "app.debug"));
    }

    [Fact]
    public void ListIndicesAndSparseIntegerKeysObservePhpKeySyntax()
    {
        var items = new Dictionary<int, object?> { [-2] = new[] { "PHP", "C#" } };
        Assert.Equal("C#", Arr.Get(items, "-2.1"));
        Assert.True(Arr.Exists(items, "-2"));
        Assert.False(Arr.Has(items, "-02"));
        Assert.False(Arr.Has(items, "-2.01"));
        Assert.False(Arr.Has(items, "-2.-1"));
        Assert.False(Arr.Has(items, "-2.2"));
        Assert.Equal("default", Arr.Get(5, null, "default"));
        Assert.False(Arr.Accessible("text"));
    }
}
