using System.Text.Json;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class FilePresenceValidationTests
{
    public static IEnumerable<object[]> LaravelCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "file-presence-validation.json")));
        var number = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++number, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(LaravelCases))]
    public void NativePresenceRulesMatchPinnedLaravel(int number, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var input = row.GetProperty("input").ValueKind == JsonValueKind.Array ? new Dictionary<string, object?>() : (Dictionary<string, object?>)Native(row.GetProperty("input"))!;
        var rules = row.GetProperty("rules").EnumerateObject().ToDictionary(property => property.Name, property => property.Value.GetString()!);
        var validator = new FileValidator(rules, options =>
        {
            foreach (var template in row.GetProperty("templates").EnumerateObject()) options.Messages[template.Name] = template.Value.GetString()!;
            if (row.TryGetProperty("customMessages", out var messages)) foreach (var message in messages.EnumerateObject()) options.Messages[message.Name] = message.Value.GetString()!;
            if (row.TryGetProperty("attributes", out var attributes)) foreach (var attribute in attributes.EnumerateObject()) options.Attributes[attribute.Name] = attribute.Value.GetString()!;
        });
        var errors = validator.Validate(input);
        Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"File presence case {number} ({row.GetProperty("source")}): {row.GetProperty("rules")}");
        Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(message => message.GetString()), errors.All());
    }
    [Fact]
    public void FailedImplicitPresenceStopsCallbacksWhileProhibitionNeedsBail()
    {
        var calls = 0;
        var later = new JsonValidationRule(_ => calls++);
        foreach (var rule in new[] { "present", "filled", "missing" })
        {
            var validator = new FileValidator(new Dictionary<string, FileValidationRule> { ["x"] = new FileValidationRule().Nullable().Rules(rule, later) });
            var input = rule == "present" ? new Dictionary<string, object?>() : new Dictionary<string, object?> { ["x"] = null };
            Assert.True(validator.Validate(input).Count > 0);
            Assert.Equal(0, calls);
        }
        var file = new MetadataFile("empty.txt", 0);
        Assert.False(new FileValidationRule().Rules("prohibited", later).Passes(file));
        Assert.Equal(1, calls);
        Assert.False(new FileValidationRule().Bail().Rules("prohibited", later).Passes(file));
        Assert.Equal(1, calls);
    }
    [Fact]
    public void EmptySelectedUploadsRemainFilledAndNeverOpenStreams()
    {
        foreach (var name in new[] { "empty.txt", "" })
        {
            var file = new MetadataFile(name, 0);
            Assert.True(new FileValidationRule().Required().Rules("present", "filled").Passes(file));
            Assert.False(new FileValidationRule().Rules("prohibited").Passes(file));
            Assert.False(new FileValidationRule().Rules("missing").Passes(file));
        }
    }
    [Fact]
    public void WildcardLabelsLiteralKeysAndFirstFailureUseTheSharedErrorBag()
    {
        var validator = new FileValidator(new Dictionary<string, string> { ["uploads.*.file"] = "present|file", [@"profile\.photo"] = "prohibited" }, options =>
        {
            options.Attributes["uploads.*.file"] = "Upload :position";
            options.Messages["present"] = ":attribute must exist.";
        });
        var input = new Dictionary<string, object?>
        {
            ["uploads"] = new[] { new Dictionary<string, object?>(), new Dictionary<string, object?> { ["file"] = new MetadataFile("x", 0) } },
            ["profile.photo"] = new MetadataFile("x", 0)
        };
        Assert.Equal(new[] { "The profile.photo field is prohibited.", "Upload 1 must exist." }, validator.Validate(input).All());
        var stopped = new FileValidator(new Dictionary<string, string> { ["a"] = "present", ["b"] = "present" }, options => options.StopOnFirstFailure = true);
        Assert.Equal(new[] { "a" }, stopped.Validate(new Dictionary<string, object?>()).ToDictionary().Keys);
    }
    private static object? Native(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object when value.TryGetProperty("$emptyPathFile", out _) => null,
        JsonValueKind.Object when value.TryGetProperty("$file", out _) => new MetadataFile(value.GetProperty("name").GetString()!, value.GetProperty("length").GetInt64()),
        JsonValueKind.Object when value.TryGetProperty("$countable", out var count) => Enumerable.Repeat<object?>(null, count.GetInt32()).ToList(),
        JsonValueKind.Object => value.EnumerateObject().ToDictionary(property => property.Name, property => Native(property.Value)),
        JsonValueKind.Array => value.EnumerateArray().Select(Native).ToArray(),
        JsonValueKind.String => value.GetString(), JsonValueKind.Number => value.GetDouble(),
        JsonValueKind.True => true, JsonValueKind.False => false, _ => null
    };
    private sealed class MetadataFile(string filename, long length) : IFormFile
    {
        public string ContentType => "application/octet-stream";
        public string ContentDisposition => "";
        public IHeaderDictionary Headers { get; } = new HeaderDictionary();
        public long Length => length;
        public string Name => "upload";
        public string FileName => filename;
        public Stream OpenReadStream() => throw new InvalidOperationException("Presence checks must not read upload streams.");
        public void CopyTo(Stream target) => throw new NotSupportedException();
        public Task CopyToAsync(Stream target, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
