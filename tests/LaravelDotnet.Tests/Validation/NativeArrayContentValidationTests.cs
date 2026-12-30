using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeArrayContentValidationTests
{
    [Fact]
    public void StringableMembersConvertOnlyWhenTheArrayRuleRuns()
    {
        var text = new NativeText("foo");
        var members = new object[] { text };
        var input = new Dictionary<string, object?> { ["x"] = members };
        var bail = new FileValidator(new Dictionary<string, string> { ["x"] = "bail|string|contains:foo" });
        Assert.Equal(1, bail.Validate(input).Count);
        Assert.Equal(0, text.Reads);
        var callbackRan = false;
        var validator = new FileValidator(new Dictionary<string, string> { ["x"] = "contains:foo|inspect" }, options => options.CustomRules["inspect"] = new JsonValidationRule(context => callbackRan = ReferenceEquals(members, context.NativeValue)));
        Assert.Equal(0, validator.Validate(input).Count);
        Assert.True(callbackRan);
        Assert.True(text.Reads > 0);
        var excluded = new FileValidator(new Dictionary<string, string> { ["x"] = "doesnt_contain:foo" });
        Assert.Equal(1, excluded.Validate(input).Count);
    }

    [Fact]
    public void ContentRulesDoNotUseUploadNamesAsScalarChoices()
    {
        using var stream = new MemoryStream("upload"u8.ToArray());
        var file = new Microsoft.AspNetCore.Http.FormFile(stream, 0, stream.Length, "copy", "foo");
        var input = new Dictionary<string, object?> { ["x"] = new object[] { file }, ["copy"] = file };
        var validator = new FileValidator(new Dictionary<string, string> { ["x"] = "DoesntContain:foo", ["copy"] = "file" });
        Assert.Equal(0, validator.Validate(input).Count);
        Assert.Equal(1, new FileValidator(new Dictionary<string, string> { ["x"] = "contains:foo" }).Validate(input).Count);
        Assert.Equal(0, stream.Position);
    }

    [Fact]
    public void JsonAndNativeScalarContentCasesShareReferenceResults()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-array-content.json")));
        var count = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray().Where(row => row.GetProperty("source").GetString() is "testValidateContains" or "nativeArrayContentCsv"))
        {
            var validator = new JsonValidator(JsonSerializer.Deserialize<Dictionary<string, string>>(row.GetProperty("rules"))!, options =>
            {
                foreach (var item in row.GetProperty("templates").EnumerateObject()) options.Messages[item.Name] = item.Value.GetString()!;
            });
            Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(message => message.GetString()), validator.Validate(row.GetProperty("input")).All());
            count++;
        }
        Assert.Equal(42, count);
    }

    private sealed class NativeText(string text)
    {
        public int Reads { get; private set; }
        public string Unreadable => throw new InvalidOperationException("Projection must not inspect stringable properties.");
        public override string ToString() { Reads++; return text; }
    }
}
