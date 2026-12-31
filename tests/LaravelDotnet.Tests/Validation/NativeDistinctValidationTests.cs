using System.Text.Json;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeDistinctValidationTests
{
    [Fact]
    public void CandidateGroupsRefreshAcrossRunsAndStaySeparateAcrossPatterns()
    {
        var validator = new FileValidator(new Dictionary<string, string> { ["left.*"] = "distinct", ["right.*"] = "distinct:strict" });
        var input = new Dictionary<string, object?> { ["left"] = new[] { "a", "a" }, ["right"] = new[] { "a", "b" } };
        Assert.Equal(new[] { "left.0", "left.1" }, validator.Validate(input).Keys);
        input["left"] = new[] { "a", "b" };
        Assert.Equal(0, validator.Validate(input).Count);
        input["right"] = new[] { "b", "b" };
        Assert.Equal(new[] { "right.0", "right.1" }, validator.Validate(input).Keys);
    }

    [Fact]
    public void StrictUploadIdentityDoesNotReadStreamsOrUseClientNames()
    {
        using var stream = new MemoryStream("upload"u8.ToArray());
        var file = new FormFile(stream, 0, stream.Length, "copy", "same.txt");
        var other = new FormFile(stream, 0, stream.Length, "copy", "same.txt");
        var validator = new FileValidator(new Dictionary<string, string> { ["files.*"] = "file|distinct:strict" });
        Assert.Equal(new[] { "files.0", "files.1" }, validator.Validate(new Dictionary<string, object?> { ["files"] = new[] { file, file } }).Keys);
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["files"] = new[] { file, other } }).Count);
        Assert.Equal(0, stream.Position);
    }

    [Fact]
    public void StringableCandidatesConvertOnlyWhenComparisonRequiresText()
    {
        var first = new CountingText(); var second = new CountingText();
        var bail = new FileValidator(new Dictionary<string, string> { ["items.*"] = "bail|string|distinct:ignore_case" });
        Assert.Equal(2, bail.Validate(new Dictionary<string, object?> { ["items"] = new[] { first, second } }).Count);
        Assert.Equal(0, first.Reads); Assert.Equal(0, second.Reads);
        var ordinary = new FileValidator(new Dictionary<string, string> { ["items.*"] = "distinct" });
        Assert.Equal(2, ordinary.Validate(new Dictionary<string, object?> { ["items"] = new[] { first, first } }).Count);
        Assert.Equal(0, first.Reads);
        var validator = new FileValidator(new Dictionary<string, string> { ["items.*"] = "distinct:ignore_case" });
        Assert.Equal(2, validator.Validate(new Dictionary<string, object?> { ["items"] = new object[] { "foo", first } }).Count);
        Assert.True(first.Reads > 0);
    }

    [Fact]
    public void MalformedNativeTextFallsBackWithoutLosingOriginalValues()
    {
        var invalid = "caf" + (char)0xdce9;
        var validator = new FileValidator(new Dictionary<string, string> { ["items.*"] = "distinct:ignore_case" });
        Assert.Equal(2, validator.Validate(new Dictionary<string, object?> { ["items"] = new[] { invalid, invalid } }).Count);
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["items"] = new[] { invalid, "CAFÉ" } }).Count);
    }

    [Fact]
    public void NonstringableCandidateErrorsMatchTheReferenceBoundary()
    {
        using var fixture = Fixture();
        var validator = new FileValidator(new Dictionary<string, string> { ["items.*"] = "distinct:ignore_case" });
        foreach (var row in fixture.RootElement.GetProperty("conversionErrors").EnumerateArray())
        {
            Assert.Equal("Error", row.GetProperty("class").GetString());
            Assert.Contains("could not be converted to string", row.GetProperty("message").GetString());
            object value = row.GetProperty("kind").GetString() == "date" ? new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero) : new object();
            Assert.Equal("Distinct ignore_case cannot convert a nonstringable object.", Assert.Throws<InvalidOperationException>(() => validator.Validate(new Dictionary<string, object?> { ["items"] = new[] { "foo", value } })).Message);
        }
    }

    [Fact]
    public void JsonAndNativeRepresentableCasesShareReferenceResults()
    {
        using var fixture = Fixture(); var count = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            if (row.GetProperty("input").GetRawText().Contains("\"$", StringComparison.Ordinal)) continue;
            var validator = new JsonValidator(JsonSerializer.Deserialize<Dictionary<string, string>>(row.GetProperty("rules"))!, options =>
            {
                foreach (var item in row.GetProperty("templates").EnumerateObject()) options.Messages[item.Name] = item.Value.GetString()!;
                if (row.TryGetProperty("customMessages", out var messages) && messages.ValueKind == JsonValueKind.Object) foreach (var item in messages.EnumerateObject()) options.Messages[item.Name] = item.Value.GetString()!;
                if (row.TryGetProperty("attributes", out var attributes) && attributes.ValueKind == JsonValueKind.Object) foreach (var item in attributes.EnumerateObject()) options.Attributes[item.Name] = item.Value.GetString()!;
            });
            Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(value => value.GetString()), validator.Validate(row.GetProperty("input")).All()); count++;
        }
        Assert.True(count > 300);
        Assert.Equal(new[] { 2, 4 }, fixture.RootElement.GetProperty("counts").EnumerateArray().Select(row => row.GetProperty("count").GetInt32()));
        Assert.Equal(6, fixture.RootElement.GetProperty("messages").GetArrayLength());
        Assert.Equal(new[] { "fe", "ff" }, fixture.RootElement.GetProperty("binaryKeyAliases").EnumerateObject().Select(row => row.Value.GetString()).Order());
    }

    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-distinct.json")));
    private sealed class CountingText
    {
        public int Reads { get; private set; }
        public string Unreadable => throw new InvalidOperationException("Projection must not inspect properties.");
        public override string ToString() { Reads++; return "foo"; }
    }
}
