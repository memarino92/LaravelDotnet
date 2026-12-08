using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayMapSpreadTests
{
    [Fact]
    public void SuppliesRowValuesFollowedByTheOuterKey()
    {
        object[][] rows = [[1, "a"], [2, "b"]];
        var withoutKey = Arr.MapSpread(rows, args => $"{args[0]}-{args[1]}");
        Assert.Equal(new[] { "1-a", "2-b" }, withoutKey.Values);
        var withKey = Arr.MapSpread(rows, args => string.Join("-", args));
        Assert.Equal(new[] { "1-a-0", "2-b-1" }, withKey.Values);
        Assert.Equal(new[] { "0", "1" }, withKey.Keys);
        Assert.All(rows, row => Assert.Equal(2, row.Length));
    }

    [Fact]
    public void EmptyRowStillSuppliesItsNamedKey()
    {
        var rows = new Dictionary<string, object?> { ["row"] = Array.Empty<string>() };
        Assert.Equal("row", Arr.MapSpread(rows, args => Assert.Single(args))["row"]);
    }
}
