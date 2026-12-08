using System.Text.Json;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public class JsonTextValidationTests
{
    [Theory]
    [InlineData("1", true)]
    [InlineData("[1,2,3]", true)]
    [InlineData("[1,   2,   3]", true)]
    [InlineData("""{"first": "John", "last": "Doe"}""", true)]
    [InlineData("""[{"first":"John","last":"Doe"},{"first":"Jane","last":"Doe"}]""", true)]
    [InlineData("1,", false)]
    [InlineData("[1,2,3", false)]
    [InlineData("[1,   2   3]", false)]
    [InlineData("""{first: "John"}""", false)]
    [InlineData("""[{first: "John"}, {first: "Jane"}]""", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("\"\\uD800\"", false)]
    [InlineData("\"\\uD800\\uDC00\"", true)]
    public void ChecksJsonText(string? text, bool expected) => Assert.Equal(expected, Str.IsJson(text));

    [Fact]
    public void RejectsNonStringsAndHonorsParserDepth()
    {
        Assert.False(Str.IsJson(Array.Empty<object>()));
        Assert.True(Str.IsJson(new string('[', 511) + new string(']', 511)));
        Assert.False(Str.IsJson(new string('[', 512) + new string(']', 512)));
    }

    [Theory]
    [InlineData("\"aslksd\"", false)]
    [InlineData("\"[]\"", true)]
    [InlineData("\"{\\\"name\\\":\\\"John\\\",\\\"age\\\":\\\"34\\\"}\"", true)]
    [InlineData("[\"array\"]", false)]
    [InlineData("null", false)]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("123", true)]
    public void AppliesJsonRuleToField(string raw, bool passes)
    {
        using var document = JsonDocument.Parse("{\"foo\":" + raw + "}");
        var validator = new JsonValidator(new Dictionary<string, string> { ["foo"] = "json" });
        var errors = validator.Validate(document.RootElement);
        Assert.Equal(passes, errors.Count == 0);
        if (!passes) Assert.Equal("The foo field must be a valid JSON string.", errors.First("foo"));
    }
}
