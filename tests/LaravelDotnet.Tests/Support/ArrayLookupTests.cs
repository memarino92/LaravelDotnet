using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayLookupTests
{
    [Fact]
    public void ReadsArrayFieldsAndUsesFallbackForMissingKeys()
    {
        var items = new Dictionary<string, object?> { ["string"] = "foo bar", ["array"] = new[] { "foo", "bar" } };
        Assert.Equal(new[] { "foo", "bar" }, Arr.Array(items, "array").Values);
        Assert.Equal(new object?[] { 1, "two" }, Arr.Array(items, "missing_key", new object?[] { 1, "two" }).Values);
        Assert.Contains("[string] must be an array", Assert.Throws<ArgumentException>(() => Arr.Array(items, "string")).Message);
    }

    [Fact]
    public void PreservesKeysAndCopiesNestedContainers()
    {
        var names = new[] { "one" };
        var items = new Dictionary<string, object?> { ["nested"] = new Dictionary<string, object?> { ["names"] = names, ["nil"] = null } };
        var result = Arr.Array(items, "nested");
        Assert.Equal(new[] { "names", "nil" }, result.Keys);
        Assert.IsType<object?[]>(result["names"])[0] = "changed";
        Assert.Equal("one", names[0]);
        Assert.Throws<ArgumentException>(() => Arr.Array(items, "nested.nil", new[] { "default" }));
    }
}
