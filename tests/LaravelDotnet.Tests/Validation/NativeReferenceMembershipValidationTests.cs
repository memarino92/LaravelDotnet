using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeReferenceMembershipValidationTests
{
    [Fact]
    public void ReferenceValuesAreReadOnEveryRunAndRetainUploadIdentity()
    {
        using var stream = new MemoryStream("upload"u8.ToArray());
        var file = new Microsoft.AspNetCore.Http.FormFile(stream, 0, stream.Length, "x", "file.txt");
        var other = new Microsoft.AspNetCore.Http.FormFile(stream, 0, stream.Length, "x", "file.txt");
        var validator = new FileValidator(new Dictionary<string, string> { ["x"] = "in_array:allowed.*" });
        var input = new Dictionary<string, object?> { ["x"] = file, ["allowed"] = new[] { file } };
        Assert.Equal(0, validator.Validate(input).Count);
        input["allowed"] = new[] { other };
        Assert.Equal("The x field must exist in allowed.*.", validator.Validate(input).First("x"));
        input["allowed"] = new[] { file };
        Assert.Equal(0, validator.Validate(input).Count);
        Assert.Equal(0, stream.Position);
    }

    [Fact]
    public void ReferenceMatchingDoesNotCastStringableObjects()
    {
        var text = new UnreadableText();
        var validator = new FileValidator(new Dictionary<string, string> { ["x"] = "InArray:allowed.*" });
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["x"] = text, ["allowed"] = new[] { text } }).Count);
        Assert.Equal(1, validator.Validate(new Dictionary<string, object?> { ["x"] = text, ["allowed"] = new[] { new UnreadableText() } }).Count);
    }

    [Fact]
    public void JsonPatternsAndMessagesMatchTheSamePinnedCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-reference-membership.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray().Where(row => row.GetProperty("source").GetString() is "nativeReferenceMembershipPatterns" or "nativeReferenceMembershipWildcardMessages" or "testValidateInArray"))
        {
            var validator = new JsonValidator(JsonSerializer.Deserialize<Dictionary<string, string>>(row.GetProperty("rules"))!, options =>
            {
                foreach (var item in row.GetProperty("templates").EnumerateObject()) options.Messages[item.Name] = item.Value.GetString()!;
                if (row.TryGetProperty("customMessages", out var messages)) foreach (var item in messages.EnumerateObject()) options.Messages[item.Name] = item.Value.GetString()!;
                if (row.TryGetProperty("attributes", out var attributes) && attributes.ValueKind == JsonValueKind.Object) foreach (var item in attributes.EnumerateObject()) options.Attributes[item.Name] = item.Value.GetString()!;
            });
            Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(value => value.GetString()), validator.Validate(row.GetProperty("input")).All());
        }
        Assert.Equal("The value of foo.2 does not exist in bar.*.", fixture.RootElement.GetProperty("messages")[0].GetProperty("message").GetString());
    }

    private sealed class UnreadableText
    {
        public override string ToString() => throw new InvalidOperationException("Reference matching must not cast objects.");
    }
}
