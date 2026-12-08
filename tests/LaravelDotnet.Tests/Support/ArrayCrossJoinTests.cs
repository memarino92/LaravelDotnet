using System.Collections;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayCrossJoinTests
{
    [Fact]
    public void EnumeratesTheLastDimensionFastest()
    {
        var result = Arr.CrossJoin([new[] { 1, 2 }, new[] { "a", "b" }, new[] { "I", "II", "III" }]);
        Assert.Equal(new[] { "1aI", "1aII", "1aIII", "1bI", "1bII", "1bIII",
            "2aI", "2aII", "2aIII", "2bI", "2bII", "2bIII" }, result.Select(row => string.Concat(row)));
        Assert.Equal(new object?[] { 1, "a", "I" }, result[0]);
    }

    [Theory]
    [InlineData(1, 3, "1a,1b,1c")]
    [InlineData(2, 2, "1a,1b,2a,2b")]
    [InlineData(2, 3, "1a,1b,1c,2a,2b,2c")]
    public void JoinsRectangularDimensions(int height, int width, string expected)
    {
        var result = Arr.CrossJoin([Enumerable.Range(1, height), new[] { "a", "b", "c" }.Take(width)]);
        Assert.Equal(expected.Split(','), result.Select(row => string.Concat(row)));
    }

    [Fact]
    public void DistinguishesNoDimensionsFromAnEmptyDimension()
    {
        Assert.Empty(Assert.Single(Arr.CrossJoin([])));
        for (var i = 0; i < 3; i++)
        {
            IEnumerable[] dimensions = [new[] { 1 }, new[] { 2 }, new[] { 3 }];
            dimensions[i] = Array.Empty<int>();
            Assert.Empty(Arr.CrossJoin(dimensions));
        }
        Assert.Empty(Arr.CrossJoin([Array.Empty<int>()]));
    }
}
