using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayJoinTests
{
    [Fact]
    public void UsesFinalGlueOnlyBetweenTheLastTwoValues()
    {
        Assert.Equal("a, b, c", Arr.Join(["a", "b", "c"], ", "));
        Assert.Equal("a, b and c", Arr.Join(["a", "b", "c"], ", ", " and "));
        Assert.Equal("a and b", Arr.Join(["a", "b"], ", ", " and "));
        Assert.Equal("a", Arr.Join(["a"], ", ", " and "));
        Assert.Equal("", Arr.Join([], ", ", " and "));
    }
}
