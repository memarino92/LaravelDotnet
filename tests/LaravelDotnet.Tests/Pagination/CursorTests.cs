using LaravelDotnet.Pagination;
using Xunit;

namespace LaravelDotnet.Tests.Pagination;

public sealed class CursorTests
{
    [Fact]
    public void EncodesParametersAndDirectionForUrls()
    {
        var cursor = new Cursor(new Dictionary<string, object?> { ["id"] = 15, ["name"] = "Taylor" }, false);
        var encoded = cursor.Encode();
        Assert.DoesNotContain("=", encoded);
        Assert.DoesNotContain("+", encoded);
        Assert.DoesNotContain("/", encoded);
        var decoded = Assert.IsType<Cursor>(Cursor.FromEncoded(encoded));
        Assert.True(decoded.PointsToPreviousItems);
        Assert.Equal(15L, decoded.Parameter("id"));
        Assert.Equal("Taylor", decoded.Parameter("name"));
        Assert.Equal(new object?[] { "Taylor", 15L }, decoded.Parameters(["name", "id"]));
        Assert.Throws<KeyNotFoundException>(() => decoded.Parameter("missing"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("invalid")]
    [InlineData("e30")]
    [InlineData("W10")]
    public void RejectsMalformedOrIncompleteTokens(string? token) => Assert.Null(Cursor.FromEncoded(token));
}
