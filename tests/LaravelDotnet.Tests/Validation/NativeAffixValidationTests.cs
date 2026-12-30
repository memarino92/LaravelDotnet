using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeAffixValidationTests
{
    [Theory]
    [InlineData("StartsWith:hello")]
    [InlineData("EndsWith:world")]
    [InlineData("DoesntStartWith:other")]
    [InlineData("DoesntEndWith:other")]
    public void StringableValuesAreRejectedWithoutReadingPropertiesOrCasting(string rule)
    {
        var validator = new FileValidator(new Dictionary<string, string> { ["x"] = rule });
        Assert.Equal(1, validator.Validate(new Dictionary<string, object?> { ["x"] = new UnreadableText() }).Count);
    }

    [Theory]
    [InlineData("starts_with:", true)]
    [InlineData("starts_with:\"\"", false)]
    public void ReplacersRetainNullAndQuotedEmptyParameters(string rule, bool nullParameter)
    {
        var calls = 0;
        var validator = new FileValidator(new Dictionary<string, string> { ["x"] = rule }, options => options.Replacers["starts_with"] = context =>
        {
            Assert.Equal(new string?[] { nullParameter ? null : "" }, context.Parameters);
            calls++;
            return "Missing prefix.";
        });
        Assert.Equal("Missing prefix.", validator.Validate(new Dictionary<string, object?> { ["x"] = 123 }).First("x"));
        Assert.Equal(1, calls);
    }

    [Fact]
    public void JsonAndNativeAffixesShareOriginalAndUnicodeReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-affixes.json")));
        var count = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray().Where(row => row.GetProperty("source").GetString()!.StartsWith("testValidate", StringComparison.Ordinal) || row.GetProperty("source").GetString() == "nativeAffixCsvUnicode"))
        {
            var validator = new JsonValidator(JsonSerializer.Deserialize<Dictionary<string, string>>(row.GetProperty("rules"))!, options =>
            {
                foreach (var item in row.GetProperty("templates").EnumerateObject()) options.Messages[item.Name] = item.Value.GetString()!;
            });
            Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(message => message.GetString()), validator.Validate(row.GetProperty("input")).All());
            count++;
        }
        Assert.Equal(74, count);
        Assert.Equal(4, fixture.RootElement.GetProperty("messages").GetArrayLength());
    }

    private sealed class UnreadableText
    {
        public string Unreadable => throw new InvalidOperationException("Projection must not inspect properties.");
        public override string ToString() => throw new InvalidOperationException("Affixes must not cast objects.");
    }
}
