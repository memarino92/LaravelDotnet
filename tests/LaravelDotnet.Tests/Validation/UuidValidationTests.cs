using System.Text.Json;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public class UuidValidationTests
{
    [Theory]
    [InlineData("a0a2a2d2-0b87-4a18-83f2-2529882be2de", true)]
    [InlineData("145a1e72-d11d-11e8-a8d5-f2801f1b9fd1", true)]
    [InlineData("00000000-0000-0000-0000-000000000000", true)]
    [InlineData("e60d3f48-95d7-4d8d-aad0-856f29a27da2", true)]
    [InlineData("ff6f8cb0-c57d-11e1-9b21-0800200c9a66", true)]
    [InlineData("ff6f8cb0-c57d-21e1-9b21-0800200c9a66", true)]
    [InlineData("ff6f8cb0-c57d-31e1-9b21-0800200c9a66", true)]
    [InlineData("ff6f8cb0-c57d-41e1-9b21-0800200c9a66", true)]
    [InlineData("ff6f8cb0-c57d-51e1-9b21-0800200c9a66", true)]
    [InlineData("FF6F8CB0-C57D-11E1-9B21-0800200C9A66", true)]
    [InlineData("not a valid uuid so we can test this", false)]
    [InlineData("zf6f8cb0-c57d-11e1-9b21-0800200c9a66", false)]
    [InlineData("145a1e72-d11d-11e8-a8d5-f2801f1b9fd1\n", false)]
    [InlineData("145a1e72-d11d-11e8-a8d5-f2801f1b9fd1 ", false)]
    [InlineData(" 145a1e72-d11d-11e8-a8d5-f2801f1b9fd1", false)]
    [InlineData("145a1e72-d11d-11e8-a8d5-f2z01f1b9fd1", false)]
    [InlineData("3f6f8cb0-c57d-11e1-9b21-0800200c9a6", false)]
    [InlineData("af6f8cb-c57d-11e1-9b21-0800200c9a66", false)]
    [InlineData("af6f8cb0c57d11e19b210800200c9a66", false)]
    [InlineData("ff6f8cb0-c57da-51e1-9b21-0800200c9a66", false)]
    [InlineData(null, false)]
    public void ChecksUuidShape(string? text, bool passes)
    {
        Assert.Equal(passes, Str.IsUuid(text));
        var validator = new JsonValidator(new Dictionary<string, string> { ["id"] = "uuid" });
        var errors = validator.Validate(JsonSerializer.SerializeToElement(new { id = text }));
        Assert.Equal(passes, errors.Count == 0);
        if (!passes) Assert.Equal("The id field must be a valid UUID.", errors.First("id"));
    }
}
