using System.Text.Json;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeExclusionValidationTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-exclusions.json")));
        var number = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++number, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void MatchesPinnedLaravelExclusionAndOutput(int number, string json) => NativeValidatedOutputTests.VerifyCase(number, json);
    [Fact]
    public void RemovalTimingMatchesDependentRulesWithoutMutatingRequestData()
    {
        using var stream = new MemoryStream("original"u8.ToArray());
        var file = new FormFile(stream, 0, stream.Length, "photo", "photo.txt");
        var parent = new Dictionary<string, object?> { ["child"] = file };
        var input = new Dictionary<string, object?> { ["kind"] = "photo", ["probe"] = "present", ["parent"] = parent, ["after"] = "present", ["keep"] = file };
        var calls = 0;
        var validator = new FileValidator(new Dictionary<string, object[]>
        {
            ["kind"] = ["exclude"],
            ["probe"] = [new JsonValidationRule(context => { calls++; Assert.Equal("photo", context.GetNativeValue("kind")); })],
            ["parent"] = ["exclude"],
            ["parent.child"] = ["required", "file"],
            ["after"] = [new JsonValidationRule(context => { calls++; Assert.True(context.HasNativeValue("parent")); Assert.False(context.HasNativeValue("parent.child")); Assert.Empty(Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(context.GetNativeValue("parent"))); Assert.Equal("photo", context.GetNativeValue("kind")); })],
            ["keep"] = ["file"]
        });
        for (var run = 0; run < 2; run++)
        {
            var selected = validator.Safe(input);
            Assert.False(selected.Has("kind")); Assert.False(selected.Has("parent")); Assert.Same(file, selected.Input("keep"));
            Assert.Equal("photo", input["kind"]); Assert.Same(parent, input["parent"]); Assert.Same(file, parent["child"]);
        }
        Assert.Equal(4, calls); Assert.Equal(0, stream.Position);
    }

    [Fact]
    public void ExclusionBypassesNullableSometimesAndLaterCallbacksButKeepsPriorFailures()
    {
        var calls = 0;
        var callback = new JsonValidationRule(_ => calls++);
        var excluded = new FileValidator(new Dictionary<string, object[]> { ["x"] = ["sometimes", "nullable", "exclude", "required", callback] });
        Assert.Empty(excluded.Validated(new Dictionary<string, object?>()));
        Assert.Empty(excluded.Validated(new Dictionary<string, object?> { ["x"] = null }));
        Assert.Equal(0, calls);
        var failure = new FileValidator(new Dictionary<string, object[]> { ["x"] = ["string", "exclude"] });
        Assert.Equal("The x field must be a string.", Assert.Throws<ValidationException>(() => failure.Safe(new Dictionary<string, object?> { ["x"] = 12 })).Errors["x"][0]);
    }

}
