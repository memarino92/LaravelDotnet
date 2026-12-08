using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringCallbackTests
{
    private const string Anonymous = "Class@anonymous\0/laravel/382.php:8$2ec";

    [Theory]
    [InlineData("Class@method", null, "Class", "method")]
    [InlineData("Class@method", "foo", "Class", "method")]
    [InlineData("Class", "foo", "Class", "foo")]
    [InlineData("Class", null, "Class", null)]
    [InlineData(Anonymous + "@method", null, Anonymous, "method")]
    [InlineData(Anonymous + "@method", "foo", Anonymous, "method")]
    [InlineData(Anonymous, "foo", Anonymous, "foo")]
    [InlineData(Anonymous, null, Anonymous, null)]
    [InlineData("Class@a@b", null, "Class", "a@b")]
    [InlineData("Class@", "fallback", "Class", "")]
    public void SeparatesTargetAndMethod(string callback, string? fallback, string target, string? method)
    {
        Assert.Equal((target, method), Str.ParseCallback(callback, fallback));
    }
}
