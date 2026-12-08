using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringNumbersTests
{
    [Theory]
    [InlineData("(555) 123-4567", "5551234567")]
    [InlineData("L4r4v3l!", "443")]
    [InlineData("Laravel!", "")]
    [InlineData("٠1２3", "13")]
    public void ExtractsAsciiDigits(string value, string expected)
    {
        Assert.Equal(expected, Str.Numbers(value));
    }

    [Fact]
    public void PreservesArrayOrderAndKeys()
    {
        Assert.Equal(new[] { "5551234567", "443", "" },
            Str.Numbers(new[] { "(555) 123-4567", "L4r4v3l", "Laravel!" }));
        Assert.Equal(new Dictionary<int, string> { [5] = "012" },
            Str.Numbers(new Dictionary<int, string> { [5] = "(012)" }));
    }
}
