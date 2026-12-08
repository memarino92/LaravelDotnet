using System.Text.Json;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public class UuidValidationTests
{
    [Theory]
    [InlineData("00000000-0000-0000-0000-000000000000", null, true)]
    [InlineData("00000000-0000-0000-0000-000000000000", 0, true)]
    [InlineData("00000000-0000-0000-0000-000000000000", 1, false)]
    [InlineData("00000000-0000-0000-0000-000000000000", 42, false)]
    [InlineData("145a1e72-d11d-11e8-a8d5-f2801f1b9fd1", null, true)]
    [InlineData("145a1e72-d11d-11e8-a8d5-f2801f1b9fd1", 1, true)]
    [InlineData("145a1e72-d11d-11e8-a8d5-f2801f1b9fd1", 4, false)]
    [InlineData("145a1e72-d11d-11e8-a8d5-f2801f1b9fd1", 42, false)]
    [InlineData("ff6f8cb0-c57d-21e1-9b21-0800200c9a66", null, true)]
    [InlineData("ff6f8cb0-c57d-21e1-9b21-0800200c9a66", 1, false)]
    [InlineData("ff6f8cb0-c57d-21e1-9b21-0800200c9a66", 2, true)]
    [InlineData("ff6f8cb0-c57d-21e1-9b21-0800200c9a66", 42, false)]
    [InlineData("76a4ba72-cc4e-3e1d-b52d-856382f408c3", null, true)]
    [InlineData("76a4ba72-cc4e-3e1d-b52d-856382f408c3", 1, false)]
    [InlineData("76a4ba72-cc4e-3e1d-b52d-856382f408c3", 3, true)]
    [InlineData("76a4ba72-cc4e-3e1d-b52d-856382f408c3", 42, false)]
    [InlineData("a0a2a2d2-0b87-4a18-83f2-2529882be2de", null, true)]
    [InlineData("a0a2a2d2-0b87-4a18-83f2-2529882be2de", 1, false)]
    [InlineData("a0a2a2d2-0b87-4a18-83f2-2529882be2de", 4, true)]
    [InlineData("a0a2a2d2-0b87-4a18-83f2-2529882be2de", 42, false)]
    [InlineData("d3b2b5a9-d433-5c58-b038-4fa13696e357", null, true)]
    [InlineData("d3b2b5a9-d433-5c58-b038-4fa13696e357", 1, false)]
    [InlineData("d3b2b5a9-d433-5c58-b038-4fa13696e357", 5, true)]
    [InlineData("d3b2b5a9-d433-5c58-b038-4fa13696e357", 42, false)]
    [InlineData("1ef97d97-b5ab-67d8-9f12-5600051f1387", null, true)]
    [InlineData("1ef97d97-b5ab-67d8-9f12-5600051f1387", 1, false)]
    [InlineData("1ef97d97-b5ab-67d8-9f12-5600051f1387", 6, true)]
    [InlineData("1ef97d97-b5ab-67d8-9f12-5600051f1387", 42, false)]
    [InlineData("0192e4b9-92eb-7aec-8707-1becfb1e3eb7", null, true)]
    [InlineData("0192e4b9-92eb-7aec-8707-1becfb1e3eb7", 1, false)]
    [InlineData("0192e4b9-92eb-7aec-8707-1becfb1e3eb7", 7, true)]
    [InlineData("0192e4b9-92eb-7aec-8707-1becfb1e3eb7", 42, false)]
    [InlineData("07e80a1f-1629-831f-811f-c595103c91b5", null, true)]
    [InlineData("07e80a1f-1629-831f-811f-c595103c91b5", 1, false)]
    [InlineData("07e80a1f-1629-831f-811f-c595103c91b5", 8, true)]
    [InlineData("07e80a1f-1629-831f-811f-c595103c91b5", 42, false)]
    [InlineData("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF", null, true)]
    [InlineData("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF", 1, false)]
    [InlineData("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF", 42, false)]
    [InlineData("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF", "max", true)]
    [InlineData("zf6f8cb0-c57d-11e1-9b21-0800200c9a66", null, false)]
    [InlineData("zf6f8cb0-c57d-11e1-9b21-0800200c9a66", 1, false)]
    [InlineData("zf6f8cb0-c57d-11e1-9b21-0800200c9a66", 4, false)]
    [InlineData("zf6f8cb0-c57d-11e1-9b21-0800200c9a66", 42, false)]
    [InlineData("urn:uuid:{0192e4b992eb7aec87071becfb1e3eb7}", 7, true)]
    [InlineData("0192e4b9-92eb-7aec-0707-1becfb1e3eb7", 7, false)]
    [InlineData("00000000-0000-0000-0000-000000000000", "nil", true)]
    public void ChecksUuidVersion(string text, object? version, bool passes)
    {
        Assert.Equal(passes, Str.IsUuid(text, version));
        var rule = version is null ? "uuid" : $"uuid:{version}";
        var validator = new JsonValidator(new Dictionary<string, string> { ["id"] = rule });
        var errors = validator.Validate(JsonSerializer.SerializeToElement(new { id = text }));
        Assert.Equal(passes, errors.Count == 0);
    }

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
