using System.Text.Json;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeValidatedOutputTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-validated.json")));
        var number = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++number, row.GetRawText()];
    }

    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void MatchesPinnedLaravelSelectionAndPruning(int number, string json)
    => VerifyCase(number, json);

    internal static void VerifyCase(int number, string json)
    {
        using var document = JsonDocument.Parse(json);
        var row = document.RootElement;
        var inputValue = FilePresenceValidationTests.Native(row.GetProperty("input"));
        var input = inputValue is Dictionary<string, object?> map ? map : new Dictionary<string, object?>();
        var rules = row.GetProperty("rules").ValueKind == JsonValueKind.Array ? new Dictionary<string, object[]>() : row.GetProperty("rules").EnumerateObject().ToDictionary(property => property.Name,
            property => property.Value.ValueKind == JsonValueKind.Array ? property.Value.EnumerateArray().Select(item => (object)item.GetString()!).ToArray() : property.Value.GetString()!.Split('|').Cast<object>().ToArray());
        var validator = new FileValidator(rules, options =>
        {
            if (row.TryGetProperty("templates", out var templates))
                foreach (var property in templates.EnumerateObject()) options.Messages[property.Name] = property.Value.GetString()!;
        });
        if (row.TryGetProperty("exception", out var exception))
        {
            Assert.Equal(exception.GetString(), Assert.Throws<ArgumentException>(() => validator.Validated(input)).Message);
            return;
        }
        if (row.TryGetProperty("errors", out var expectedErrors))
        {
            var errors = Assert.Throws<ValidationException>(() => validator.Validated(input, row.GetProperty("prune").GetBoolean())).Errors;
            Compare(FilePresenceValidationTests.Native(expectedErrors), errors.ToDictionary());
            return;
        }
        var actual = validator.Validated(input, row.GetProperty("prune").GetBoolean());
        Compare(FilePresenceValidationTests.Native(row.GetProperty("expected")), actual, $"Reference case {number}");
    }

    internal static void Compare(object? expected, object? actual, string context = "Value")
    {
        if (expected is IFormFile file)
        {
            var upload = Assert.IsAssignableFrom<IFormFile>(actual);
            Assert.Equal(file.FileName, upload.FileName); Assert.Equal(file.Length, upload.Length);
        }
        else if (Arr.Accessible(expected))
        {
            Assert.True(Arr.Accessible(actual), context);
            var entries = Arr.Entries(expected!).ToArray(); var values = Arr.Entries(actual!).ToArray();
            Assert.Equal(entries.Select(pair => pair.Key), values.Select(pair => pair.Key));
            for (var index = 0; index < entries.Length; index++) Compare(entries[index].Value, values[index].Value, context + "." + entries[index].Key);
        }
        else if (expected is not null && expected.GetType().Name == "StringableValue") Assert.Equal(expected.ToString(), actual?.ToString());
        else Assert.Equal(expected, actual);
    }

    [Fact]
    public void JsonNullParentsRemainNullAndNativeFailuresThrowBeforeExtraction()
    {
        var validator = new FileValidator(new Dictionary<string, object[]> { ["profile"] = ["nullable", "array"], ["profile.name"] = ["nullable", "string"] });
        var nullValue = JsonSerializer.SerializeToElement<object?>(null);
        var result = validator.Validated(new Dictionary<string, object?> { ["profile"] = nullValue }, excludeUnvalidatedArrayKeys: true);
        Assert.True(result.ContainsKey("profile")); Assert.Null(result["profile"]);
        var failure = Assert.Throws<ValidationException>(() => validator.Safe(new Dictionary<string, object?> { ["profile"] = "invalid" }));
        Assert.Equal(new[] { "profile" }, failure.Errors.ToDictionary().Keys);
    }

    [Fact]
    public void SelectsOnceAndDetachesContainersWhilePreservingNativeLeaves()
    {
        var calls = 0; using var stream = new MemoryStream("content"u8.ToArray());
        var file = new FormFile(stream, 0, stream.Length, "photo", "photo.txt");
        var nested = new Dictionary<string, object?> { ["photo"] = file, ["extra"] = "private" };
        var input = new Dictionary<string, object?> { ["profile"] = nested, ["secret"] = "private" };
        var validator = new FileValidator(new Dictionary<string, object[]> { ["profile"] = ["array", new JsonValidationRule(_ => calls++)], ["profile.photo"] = ["file"] });
        var output = validator.Safe(input, excludeUnvalidatedArrayKeys: true);
        Assert.Equal(1, calls); Assert.Same(file, output.Input("profile.photo")); Assert.False(output.Has("secret")); Assert.False(output.Has("profile.extra"));
        var profile = Assert.IsType<Dictionary<string, object?>>(output.Input("profile")); profile["photo"] = "changed";
        Assert.Same(file, nested["photo"]); Assert.Equal(0, stream.Position);
        Assert.Equal(new[] { "profile" }, validator.Safe(input, ["profile"]).Keys);
    }
}
