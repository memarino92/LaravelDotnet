using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeMembershipValidationTests
{
    [Fact]
    public void ParameterParsingMatchesPinnedPhpCsvAndPreservesEmptyFields()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-membership.json")));
        foreach (var row in fixture.RootElement.GetProperty("csv").EnumerateArray())
        {
            var parameters = row.GetProperty("parameters").GetString();
            var expected = row.GetProperty("values").EnumerateArray().Select(value => value.ValueKind == JsonValueKind.Null ? null : value.GetString()).ToArray();
            var declaration = new Dictionary<string, string> { ["x"] = "inspect:" + parameters };
            var calls = 0;
            var check = new JsonValidationRule(context => { Assert.Equal(expected, context.Parameters); calls++; });
            var native = new FileValidator(declaration, options => options.CustomRules["inspect"] = check);
            Assert.Equal(0, native.Validate(new Dictionary<string, object?> { ["x"] = 1 }).Count);
            var json = new JsonValidator(declaration, options => options.CustomRules["inspect"] = check);
            Assert.Equal(0, json.Validate(JsonSerializer.SerializeToElement(new { x = 1 })).Count);
            Assert.Equal(2, calls);
        }
    }

    [Theory]
    [InlineData("in:foo", false)]
    [InlineData("not_in:foo", true)]
    public void MembershipNeverCastsClientFilenamesOrOpensUploadStreams(string rule, bool valid)
    {
        using var stream = new MemoryStream("upload"u8.ToArray());
        var file = new Microsoft.AspNetCore.Http.FormFile(stream, 0, stream.Length, "x", "foo");
        var validator = new FileValidator(new Dictionary<string, string> { ["x"] = rule });
        Assert.Equal(valid, validator.Validate(new Dictionary<string, object?> { ["x"] = file }).Count == 0);
        Assert.Equal(0, stream.Position);
    }

    [Fact]
    public void NativeChoiceMessagesRetainAliasesAndOriginalParametersForReplacers()
    {
        var validator = new FileValidator(new Dictionary<string, string> { ["x"] = "in:foo,,bar" }, options =>
        {
            options.Messages["in"] = ":attribute must use :values.";
            options.Attributes["x"] = "choice";
            options.Values["x"] = new Dictionary<string, string> { ["foo"] = "First", ["bar"] = "Last" };
            options.Replacers["in"] = context =>
            {
                Assert.Equal(new string?[] { "foo", "", "bar" }, context.Parameters);
                Assert.Equal("choice must use :values.", context.Message);
                return context.Message.Replace(":values", string.Join(", ", context.Parameters.Select(value => context.GetDisplayableValue(context.Attribute, value))), StringComparison.Ordinal) + " Retry.";
            };
        });
        Assert.Equal("choice must use First, , Last. Retry.", validator.Validate(new Dictionary<string, object?> { ["x"] = "bad" }).First("x"));
    }
}
