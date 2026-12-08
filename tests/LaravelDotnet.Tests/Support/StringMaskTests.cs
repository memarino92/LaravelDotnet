using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringMaskTests
{
    [Theory]
    [InlineData("taylor@email.com", "*", 3, null, "tay*************")]
    [InlineData("taylor@email.com", "*", 0, 6, "******@email.com")]
    [InlineData("taylor@email.com", "*", -13, null, "tay*************")]
    [InlineData("taylor@email.com", "*", -13, 3, "tay***@email.com")]
    [InlineData("taylor@email.com", "*", -17, null, "****************")]
    [InlineData("taylor@email.com", "*", -99, 5, "*****r@email.com")]
    [InlineData("taylor@email.com", "*", 16, null, "taylor@email.com")]
    [InlineData("taylor@email.com", "*", 16, 99, "taylor@email.com")]
    [InlineData("taylor@email.com", "", 3, null, "taylor@email.com")]
    [InlineData("taylor@email.com", "something", 3, null, "taysssssssssssss")]
    [InlineData("这是一段中文", "*", 3, null, "这是一***")]
    [InlineData("这是一段中文", "*", 0, 2, "**一段中文")]
    [InlineData("maan@email.com", "*", 2, 1, "ma*n@email.com")]
    [InlineData("maan@email.com", "*", 2, 3, "ma***email.com")]
    [InlineData("maan@email.com", "*", 2, null, "ma************")]
    [InlineData("maria@email.com", "*", 4, 1, "mari*@email.com")]
    [InlineData("tamara@email.com", "*", 5, 1, "tamar*@email.com")]
    [InlineData("maria@email.com", "*", 0, 1, "*aria@email.com")]
    [InlineData("maria@email.com", "*", -1, 1, "maria@email.co*")]
    [InlineData("maria@email.com", "*", -1, null, "maria@email.co*")]
    [InlineData("maria@email.com", "*", -15, null, "***************")]
    [InlineData("maria@email.com", "*", 0, null, "***************")]
    [InlineData("José Pérez García", "*", 5, 5, "José ***** García")]
    [InlineData("José Pérez García", "*", -12, 5, "José ***** García")]
    [InlineData("A🚀BC", "🌑!", 1, -1, "A🌑🌑C")]
    public void MasksCodePointsInRange(string value, string mask, int index, int? length, string expected)
    {
        Assert.Equal(expected, Str.Mask(value, mask, index, length));
    }
}
