using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeFieldEqualityValidationTests
{
    [Fact]
    public void UploadsAndStringableObjectsCompareByIdentityWithoutCastingOrReading()
    {
        using var stream = new MemoryStream("upload"u8.ToArray());
        var file = new Microsoft.AspNetCore.Http.FormFile(stream, 0, stream.Length, "x", "same.txt");
        var otherFile = new Microsoft.AspNetCore.Http.FormFile(stream, 0, stream.Length, "x", "same.txt");
        var text = new UnreadableStringable(); var otherText = new UnreadableStringable();
        foreach (var (left, right, expected) in new (object Left, object Right, bool Equal)[] { (file, file, true), (file, otherFile, false), (text, text, true), (text, otherText, false) })
        {
            var input = new Dictionary<string, object?> { ["x"] = left, ["other"] = right, ["x_confirmation"] = right };
            foreach (var rule in new[] { "same:other", "confirmed", "confirmed:other" })
                Assert.Equal(expected, new FileValidator(new Dictionary<string, string> { ["x"] = rule }).Validate(input).Count == 0);
            Assert.Equal(!expected, new FileValidator(new Dictionary<string, string> { ["x"] = "different:other" }).Validate(input).Count == 0);
        }
        Assert.Equal(0, stream.Position);
    }

    [Fact]
    public void ConfirmationRetainsLiteralDotsAndAsterisksInFieldNames()
    {
        var validator = new FileValidator(new Dictionary<string, string> { [@"rows.*.literal\.value\*"] = "confirmed" });
        var input = new Dictionary<string, object?> { ["rows"] = new[] { new Dictionary<string, object?> { ["literal.value*"] = "one", ["literal.value*_confirmation"] = "one" } } };
        Assert.Equal(0, validator.Validate(input).Count);
    }

    [Fact]
    public void NativeAndJsonReferenceMessagesMatchPinnedWildcardPositions()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-field-equality.json")));
        var row = fixture.RootElement.GetProperty("cases").EnumerateArray().Single(row => row.GetProperty("source").GetString() == "nativeFieldEqualityWildcardMessages" && row.GetProperty("rules").EnumerateObject().First().Value.GetString()!.StartsWith("same", StringComparison.Ordinal));
        var validator = new JsonValidator(JsonSerializer.Deserialize<Dictionary<string, string>>(row.GetProperty("rules"))!, options =>
        {
            foreach (var item in row.GetProperty("attributes").EnumerateObject()) options.Attributes[item.Name] = item.Value.GetString()!;
            foreach (var item in row.GetProperty("customMessages").EnumerateObject()) options.Messages[item.Name] = item.Value.GetString()!;
        });
        Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(value => value.GetString()), validator.Validate(row.GetProperty("input")).All());
    }

    private sealed class UnreadableStringable
    {
        public override string ToString() => throw new InvalidOperationException("Equality must not cast objects.");
    }
}
