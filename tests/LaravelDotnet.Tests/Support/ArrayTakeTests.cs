using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayTakeTests
{
    [Theory]
    [InlineData(3, 1, 2, 3)]
    [InlineData(-3, 4, 5, 6)]
    [InlineData(0)]
    [InlineData(10, 1, 2, 3, 4, 5, 6)]
    [InlineData(-10, 1, 2, 3, 4, 5, 6)]
    [InlineData(int.MinValue, 1, 2, 3, 4, 5, 6)]
    public void TakesFromEitherEnd(int limit, params int[] expected)
    {
        var taken = Arr.Take(new[] { 1, 2, 3, 4, 5, 6 }, limit);
        Assert.Equal(expected, taken.Values.Cast<int>());
        Assert.True(Arr.IsList(taken));
    }

    [Fact]
    public void ReindexesOnlyIntegerKeys()
    {
        var data = new Dictionary<string, object?> { ["a"] = 1, ["-7"] = 2, ["01"] = null, ["8"] = 4 };
        Assert.Equal(new[] { "0", "01", "1" }, Arr.Take(data, -3).Keys);
    }
}
