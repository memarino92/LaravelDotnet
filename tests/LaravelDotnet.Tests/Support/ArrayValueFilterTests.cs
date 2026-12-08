using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayValueFilterTests
{
    [Fact]
    public void ScalarAndArrayFiltersPreserveKeysOrderAndDuplicates()
    {
        var fields = new Dictionary<string, object?> { ["name"] = "taylor", ["age"] = 26, ["city"] = "austin" };
        Assert.Equal(new[] { "age" }, Arr.OnlyValues(fields, 26).Keys);
        Assert.Equal(new[] { "name", "city" }, Arr.ExceptValues(fields, new[] { 26 }).Keys);
        var items = new[] { "foo", "bar", "baz", "qux" };
        Assert.Equal(new[] { "0", "2" }, Arr.OnlyValues(items, new[] { "foo", "baz" }).Keys);
        Assert.Equal(new[] { "1", "3" }, Arr.ExceptValues(items, new[] { "foo", "baz" }).Keys);
        Assert.Empty(Arr.OnlyValues(items, Array.Empty<string>()));
        Assert.Equal(items, Arr.ExceptValues(items, Array.Empty<string>()).Values);
        Assert.Equal(new[] { "0", "2" }, Arr.OnlyValues(new[] { 1, 2, 1, 3 }, 1).Keys);
    }

    [Fact]
    public void StrictComparisonDistinguishesStringsAndBooleansFromNumbers()
    {
        object[] items = [1, "1", 2, "2", 3];
        int[] numbers = [1, 2, 3];
        Assert.Equal(items, Arr.OnlyValues(items, numbers).Values);
        Assert.Empty(Arr.ExceptValues(items, numbers));
        Assert.Equal(new[] { "0", "2", "4" }, Arr.OnlyValues(items, numbers, true).Keys);
        Assert.Equal(new[] { "1", "3" }, Arr.ExceptValues(items, numbers, true).Keys);
        object[] flags = [true, false, 1, 0];
        Assert.Equal(flags, Arr.OnlyValues(flags, new[] { 1, 0 }).Values);
        Assert.Equal(new object[] { true, false }, Arr.ExceptValues(flags, new[] { 1, 0 }, true).Values);
    }
}
