using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeConditionalValidationTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-conditional.json")));
        var number = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++number, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void MatchesPinnedConditionalObjectsAndPreparationTrace(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var expectedTrace = row.GetProperty("trace").EnumerateArray().Select(value => value.Clone()).ToArray(); var cursor = 0;
        var builders = new Dictionary<string, object>();
        object Rule(JsonElement descriptor)
        {
            var id = descriptor.GetProperty("id").GetString()!;
            if (builders.TryGetValue(id, out var existing)) return existing;
            var callback = descriptor.GetProperty("callback").GetBoolean();
            bool Condition()
            {
                if (!callback) return descriptor.GetProperty("condition").GetBoolean();
                Assert.True(cursor < expectedTrace.Length, $"Unexpected preparation call in reference case {number}");
                var expected = expectedTrace[cursor++]; Assert.Equal(id, expected.GetProperty("id").GetString()); return expected.GetProperty("value").GetBoolean();
            }
            object result = descriptor.GetProperty("$conditional").GetString() switch
            {
                "RequiredIf" => callback ? LaravelDotnet.Validation.Rule.RequiredIf(Condition) : LaravelDotnet.Validation.Rule.RequiredIf(Condition()),
                "RequiredUnless" => callback ? LaravelDotnet.Validation.Rule.RequiredUnless(Condition) : LaravelDotnet.Validation.Rule.RequiredUnless(Condition()),
                "ProhibitedIf" => callback ? LaravelDotnet.Validation.Rule.ProhibitedIf(Condition) : LaravelDotnet.Validation.Rule.ProhibitedIf(Condition()),
                "ProhibitedUnless" => callback ? LaravelDotnet.Validation.Rule.ProhibitedUnless(Condition) : LaravelDotnet.Validation.Rule.ProhibitedUnless(Condition()),
                "ExcludeIf" => callback ? LaravelDotnet.Validation.Rule.ExcludeIf(Condition) : LaravelDotnet.Validation.Rule.ExcludeIf(Condition()),
                "ExcludeUnless" => callback ? LaravelDotnet.Validation.Rule.ExcludeUnless(Condition) : LaravelDotnet.Validation.Rule.ExcludeUnless(Condition()),
                _ => throw new InvalidDataException("Unknown conditional builder")
            };
            builders.Add(id, result); return result;
        }
        object[] Declaration(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.String => value.GetString()!.Split('|').Cast<object>().ToArray(),
            JsonValueKind.Array => value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? (object)item.GetString()! : Rule(item)).ToArray(),
            _ => [Rule(value)]
        };
        var rules = row.GetProperty("rules").EnumerateObject().ToDictionary(property => property.Name, property => Declaration(property.Value));
        var nativeInput = FilePresenceValidationTests.Native(row.GetProperty("input"));
        var input = nativeInput is Dictionary<string, object?> map ? map : new Dictionary<string, object?>();
        var validator = new FileValidator(rules, options =>
        {
            options.StopOnFirstFailure = row.GetProperty("stop").GetBoolean();
            foreach (var property in row.GetProperty("templates").EnumerateObject()) options.Messages[property.Name] = property.Value.GetString()!;
        });
        Assert.Equal(0, cursor);
        if (row.TryGetProperty("errors", out var expectedErrors))
            NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(expectedErrors), Assert.Throws<ValidationException>(() => validator.Validated(input, row.GetProperty("prune").GetBoolean())).Errors);
        else NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(row.GetProperty("expected")), validator.Validated(input, row.GetProperty("prune").GetBoolean()));
        Assert.Equal(expectedTrace.Length, cursor);
    }

    [Fact]
    public void PreparesEveryWildcardBeforeValidationAndRefreshesForNewData()
    {
        var calls = 0; var enabled = false; var expected = 3;
        var rule = new RequiredIfRule(() => { calls++; return enabled; });
        var validator = new FileValidator(new Dictionary<string, object[]>
        {
            ["probe"] = [new JsonValidationRule(_ => { Assert.Equal(expected, calls); enabled = true; })],
            ["rows.*.value"] = [rule]
        });
        Assert.Equal(0, calls);
        var input = new Dictionary<string, object?> { ["probe"] = "present", ["rows"] = new[] { new Dictionary<string, object?>(), new(), new() } };
        Assert.Equal(0, validator.Validate(input).Count); Assert.Equal(3, calls);
        expected = 5; input["rows"] = new[] { new Dictionary<string, object?>(), new() };
        Assert.Equal(new[] { "rows.0.value", "rows.1.value" }, validator.Validate(input).ToDictionary().Keys); Assert.Equal(5, calls);
    }

    [Fact]
    public void PreparationExceptionsPropagateBeforeAnyFieldCallbackRuns()
    {
        var validated = false; var failure = new InvalidOperationException("condition failed");
        var validator = new FileValidator(new Dictionary<string, object[]>
        {
            ["probe"] = [new JsonValidationRule(_ => validated = true)], ["photo"] = [new ExcludeIfRule(() => throw failure)]
        });
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => validator.Validate(new Dictionary<string, object?> { ["probe"] = "present" })));
        Assert.False(validated);
    }
}
