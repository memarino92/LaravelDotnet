using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayRejectTests
{
    [Fact]
    public void RejectsEvenNumbersAndPreservesSparseKeys()
    {
        var result = Arr.Reject(new[] { 1, 2, 3, 4, 5, 6 }, (value, _) => (int)value! % 2 == 0);
        Assert.Equal(new[] { "0", "2", "4" }, result.Keys);
        Assert.Equal(new object?[] { 1, 3, 5 }, result.Values);
    }

    [Fact]
    public void PreservesAssociativeKeysAndSupportsKeyPredicates()
    {
        var source = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2, ["c"] = 3, ["d"] = 4 };
        var result = Arr.Reject(source, (value, _) => (int)value! > 2);
        Assert.Equal(new Dictionary<string, object?> { ["a"] = 1, ["b"] = 2 }, result);
        Assert.Equal("b", Assert.Single(Arr.Reject(result, (_, key) => key == "a")).Key);
    }
}
