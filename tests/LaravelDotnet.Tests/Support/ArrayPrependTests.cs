using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayPrependTests
{
    [Fact]
    public void PrependsToListsAndReindexesOnlyNumericKeys()
    {
        Assert.Equal(new[] { "zero" }, Arr.Prepend(Array.Empty<string>(), "zero").Values);
        Assert.Equal(new[] { "zero", "" }, Arr.Prepend(new[] { "" }, "zero").Values);
        Assert.Equal(new[] { "zero", "one", "two", "three", "four" },
            Arr.Prepend(new[] { "one", "two", "three", "four" }, "zero").Values);
        var mixed = new Dictionary<string, object?> { ["-7"] = "one", ["label"] = "two", ["90"] = "three" };
        var result = Arr.Prepend(mixed, new[] { "zero" });
        Assert.Equal(new[] { "0", "1", "label", "2" }, result.Keys);
        Assert.Equal(new object?[] { "zero" }, Assert.IsType<object?[]>(result["0"]));
    }

    [Theory]
    [InlineData("zero")]
    [InlineData("")]
    [InlineData(null)]
    public void ExplicitKeyGoesFirstAndTakesPrecedence(string? key)
    {
        var items = new Dictionary<string, object?> { ["one"] = 1, ["two"] = 2 };
        Assert.Equal(new object?[] { 0, 1, 2 }, Arr.Prepend(items, 0, key).Values);
        var normalized = key ?? "";
        items[normalized] = "old";
        var result = Arr.Prepend(items, new[] { "zero" }, key);
        Assert.Equal(new[] { normalized, "one", "two" }, result.Keys);
        Assert.Equal(new object?[] { "zero" }, Assert.IsType<object?[]>(result[normalized]));
        Assert.Equal("old", items[normalized]);
        Assert.Null(Arr.Prepend(new[] { "one", "two" }, null, key)[normalized]);
    }
}
