using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// ValidationValidatorTest::testValidateInArray and strict flattened reference matching.
public sealed class ReferenceMembershipValidationTests
{
    [Theory]
    [InlineData("{\"foo\":[1,2,3],\"bar\":[1,2]}", "foo.*", "bar.*", "foo.2")]
    [InlineData("{\"foo\":[1,2],\"bar\":[1,2,3]}", "foo.*", "bar.*", "")]
    [InlineData("{\"foo\":[{\"bar_id\":5},{\"bar_id\":2}],\"bar\":[{\"id\":1,\"0\":{\"id\":2}}]}", "foo.*.bar_id", "bar.*.id", "foo.0.bar_id")]
    [InlineData("{\"foo\":[{\"bar_id\":1},{\"bar_id\":2}],\"bar\":[{\"id\":1,\"0\":{\"id\":2}}]}", "foo.*.bar_id", "bar.*.id", "")]
    [InlineData("{\"value\":\"1\",\"allowed\":[1]}", "value", "allowed.*", "value")]
    [InlineData("{\"value\":1,\"allowed\":[1.0]}", "value", "allowed.*", "value")]
    [InlineData("{\"value\":1.0,\"allowed\":[1.0]}", "value", "allowed.*", "")]
    [InlineData("{\"value\":true,\"allowed\":[1]}", "value", "allowed.*", "value")]
    [InlineData("{\"value\":false,\"allowed\":[false]}", "value", "allowed.*", "")]
    [InlineData("{\"value\":\"foo\",\"allowed\":\"foo\"}", "value", "allowed", "")]
    [InlineData("{\"value\":1,\"allowed\":[1]}", "value", "allowed", "value")]
    [InlineData("{\"value\":[],\"allowed\":[[]]}", "value", "allowed.*", "")]
    [InlineData("{\"value\":[1],\"allowed\":[[1]]}", "value", "allowed.*", "value")]
    [InlineData("{\"value\":1,\"allowed.values\":[1]}", "value", "allowed\\.values.*", "value")]
    [InlineData("{\"value\":1,\"allowed\":{\"*\":1}}", "value", "allowed.\\*", "value")]
    [InlineData("{\"value\":1,\"allowed\":{\"\":{\"id\":1}}}", "value", "allowed.*.id", "")]
    [InlineData("{\"value\":9,\"allowed\":[1],\"allowed_extra\":[9]}", "value", "allowed*.*", "value")]
    [InlineData("{\"foo\":[1,2]}", "foo.*", "foo.*", "")]
    [InlineData("{\"value\":1}", "value", "missing.*", "value")]
    [InlineData("{\"value\":null,\"allowed\":[null]}", "value", "allowed.*", "")]
    public void UsesStrictReferenceMembershipAndConcreteErrorPaths(string json, string attribute, string reference, string expected)
    {
        using var input = JsonDocument.Parse(json);
        var errors = new JsonValidator(new Dictionary<string, string> { [attribute] = "in_array:" + reference }).Validate(input.RootElement);
        Assert.Equal(expected.Length == 0 ? Array.Empty<string>() : expected.Split(','), errors.Keys);
        foreach (var key in errors.Keys)
            Assert.Equal($"The {key.Replace('_', ' ')} field must exist in {reference.Replace('_', ' ')}.", errors.First(key));
    }
    [Fact]
    public void MissingParametersAreRejectedAndOptionalFieldsStillSkipValidation()
    {
        Assert.Throws<ArgumentException>(() => new JsonValidator(new Dictionary<string, string> { ["value"] = "in_array" }));
        using var input = JsonDocument.Parse("{\"allowed\":[1]}");
        Assert.Equal(0, new JsonValidator(new Dictionary<string, string> { ["value"] = "in_array:allowed.*" }).Validate(input.RootElement).Count);
    }
    [Fact]
    public void ReferenceValuesAreNotCachedBetweenInputDocuments()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["value"] = "in_array:allowed.*" });
        using var first = JsonDocument.Parse("{\"value\":1,\"allowed\":[1]}"); using var second = JsonDocument.Parse("{\"value\":1,\"allowed\":[2]}");
        Assert.Equal(0, validator.Validate(first.RootElement).Count); Assert.NotEmpty(validator.Validate(second.RootElement).All());
    }
}
