using System.Text;
using LaravelDotnet.Http;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Http;

public class RequestClampTests
{
    // TestsInteractsWithDataContract::assertDataClampContract.
    [Theory]
    [InlineData("per_page", 100, 101, 0, 100)]
    [InlineData("per_page", -10, 10, 0, 10)]
    [InlineData("per_page_2", 25, 100, 1, 25)]
    [InlineData("per_page", 1, 250, 99, 100)]
    [InlineData("per_page", 1.11, 22.4, 2, 22.4)]
    [InlineData("float", 1, 10, 0, 9.24)]
    [InlineData("numeric_string", 1, 100, 0, 50)]
    [InlineData("empty", 10, 100, 15, 15)]
    [InlineData("string", 10, 100, 15, 15)]
    [InlineData("partial", 10, 100, 15, 15)]
    [InlineData("padded", 1, 100, 0, 30)]
    [InlineData("bool", 10, 100, 15, 15)]
    [InlineData("list", 10, 100, 15, 15)]
    [InlineData("absent", 100, 20, 0, 20)]
    public async Task BoundsNumericInputsAndDefaults(string key, double min, double max, double fallback, double expected)
    {
        var request = new DefaultHttpContext().Request;
        request.ContentType = "application/json";
        const string json = """
            {"per_page":100,"float":9.24,"numeric_string":"50","empty":"","string":"string",
             "partial":"30px","padded":"\f3e1\u000b","bool":true,"list":[15]}
            """;
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var input = await request.ReadLaravelInputAsync();
        Assert.Equal(expected, input.Clamp(key, min, max, fallback));
    }

    [Fact]
    public void SupportNumberClampPreservesTheNumericType()
    {
        // SupportNumberTest::testClamp.
        Assert.Equal(2, Number.Clamp(1, 2, 3));
        Assert.Equal(3, Number.Clamp(5, 2, 3));
        Assert.Equal(5, Number.Clamp(5, 1, 10));
        Assert.Equal(4.5, Number.Clamp(4.5, 1.0, 10.0));
        Assert.Equal(1, Number.Clamp(-10, 1, 5));
        Assert.Equal(long.MaxValue - 1, Number.Clamp(long.MaxValue - 1, 0L, long.MaxValue));
    }
}
