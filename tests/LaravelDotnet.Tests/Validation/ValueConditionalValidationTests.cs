using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// ValidationValidatorTest required/prohibited/present/missing/accepted/declined if/unless cases.
public sealed class ValueConditionalValidationTests
{
    [Theory]
    [InlineData("{\"other\":\"taylor\"}", "required_if:other,taylor", true)]
    [InlineData("{\"other\":\"taylor\",\"value\":\"otwell\"}", "required_if:other,taylor", false)]
    [InlineData("{\"other\":\"dayle\",\"value\":\"\"}", "RequiredIf:other,taylor,dayle", true)]
    [InlineData("{\"other\":true}", "required_if:other,false", false)]
    [InlineData("{\"other\":true}", "required_if:other,null", false)]
    [InlineData("{\"other\":true}", "required_if:other,true", true)]
    [InlineData("{\"other\":true}", "required_if:other,1", false)]
    [InlineData("{\"other\":false}", "required_if:other,false", true)]
    [InlineData("{\"other\":0}", "required_if:other,0", true)]
    [InlineData("{\"other\":\"0\"}", "required_if:other,0", true)]
    [InlineData("{\"other\":1}", "required_if:other,1", true)]
    [InlineData("{\"other\":null}", "required_if:other,NULL", true)]
    [InlineData("{}", "required_if:other,null", false)]
    [InlineData("{}", "required_unless:other,null", false)]
    [InlineData("{}", "required_unless:other,false", true)]
    [InlineData("{\"other\":\"dayle\"}", "required_unless:other,taylor,dayle", false)]
    [InlineData("{\"other\":\"bob\"}", "required_unless:other,taylor,dayle", true)]
    [InlineData("{\"other\":1,\"value\":\"text\"}", "prohibited_if:other,1", true)]
    [InlineData("{\"other\":1,\"value\":false}", "prohibited_if:other,1", true)]
    [InlineData("{\"other\":1,\"value\":null}", "prohibited_if:other,1", false)]
    [InlineData("{\"other\":1,\"value\":[]}", "prohibited_if:other,1", false)]
    [InlineData("{\"other\":1}", "prohibited_if:other,1", false)]
    [InlineData("{\"other\":2,\"value\":\"text\"}", "prohibited_unless:other,1", true)]
    [InlineData("{\"other\":1,\"value\":\"text\"}", "prohibited_unless:other,1", false)]
    [InlineData("{\"other\":1}", "present_if:other,1", true)]
    [InlineData("{\"other\":1,\"value\":null}", "present_if:other,1", false)]
    [InlineData("{\"other\":1,\"value\":\"\"}", "present_if:other,1", false)]
    [InlineData("{\"other\":2}", "present_unless:other,1", true)]
    [InlineData("{\"other\":1}", "present_unless:other,1", false)]
    [InlineData("{\"other\":1,\"value\":null}", "missing_if:other,1", true)]
    [InlineData("{\"other\":1,\"value\":\"\"}", "missing_if:other,1", true)]
    [InlineData("{\"other\":1,\"value\":[]}", "missing_if:other,1", true)]
    [InlineData("{\"other\":1}", "missing_if:other,1", false)]
    [InlineData("{\"other\":2,\"value\":0}", "missing_unless:other,1", true)]
    [InlineData("{\"other\":1,\"value\":0}", "missing_unless:other,1", false)]
    [InlineData("{\"other\":1,\"value\":\"yes\"}", "accepted_if:other,1", false)]
    [InlineData("{\"other\":1,\"value\":false}", "accepted_if:other,1", true)]
    [InlineData("{\"other\":1}", "accepted_if:other,1", true)]
    [InlineData("{\"other\":2}", "accepted_if:other,1", false)]
    [InlineData("{}", "accepted_if:other,null", true)]
    [InlineData("{\"other\":1,\"value\":false}", "declined_if:other,1", false)]
    [InlineData("{\"other\":1,\"value\":true}", "declined_if:other,1", true)]
    [InlineData("{\"other\":1}", "declined_if:other,1", true)]
    public void AppliesValueDependentRules(string json, string rule, bool fails)
    {
        using var input = JsonDocument.Parse(json);
        var errors = new JsonValidator(new Dictionary<string, string> { ["value"] = rule }).Validate(input.RootElement);
        Assert.Equal(fails, errors.Count > 0);
        if (fails) Assert.Equal(new[] { "value" }, errors.Keys);
    }
    [Theory]
    [InlineData("1", "true", true)]
    [InlineData("0", "true", false)]
    [InlineData("0", "false", true)]
    [InlineData("\"1\"", "true", true)]
    [InlineData("\"0\"", "false", true)]
    [InlineData("[\"test\"]", "true", true)]
    public void BooleanRuleConvertsConditionValuesBeforeComparison(string json, string expected, bool missing)
    {
        using var input = JsonDocument.Parse("{\"other\":" + json + "}");
        var errors = new JsonValidator(new Dictionary<string, string> { ["other"] = "required|boolean", ["value"] = "required_if:other," + expected }).Validate(input.RootElement);
        Assert.Equal(missing, errors.Keys.Contains("value"));
    }
    [Fact]
    public void NestedWildcardsBindToCurrentRowAndBooleanMetadataWorksBeforeValidation()
    {
        using var input = JsonDocument.Parse("{\"items\":[{\"flag\":\"1\"},{\"flag\":\"0\"}]}");
        var validator = new JsonValidator(new Dictionary<string, string>
        { ["items.*.name"] = "required_if:items.*.flag,true", ["items.*.flag"] = "boolean" });
        var errors = validator.Validate(input.RootElement); Assert.Equal(new[] { "items.0.name" }, errors.Keys);
        Assert.Equal("The items.0.name field is required when items.0.flag is 1.", errors.First());
    }
    [Fact]
    public void FormatsActualValuesAndUnlessChoiceListsLikeLaravel()
    {
        using var input = JsonDocument.Parse("{\"other\":\"bob\",\"enabled\":null}");
        var errors = new JsonValidator(new Dictionary<string, string>
        { ["name"] = "required_unless:other,taylor,dayle", ["state"] = "present_if:enabled,null" }).Validate(input.RootElement);
        Assert.Equal("The name field is required unless other is in taylor, dayle.", errors.First("name"));
        Assert.Equal("The state field must be present when enabled is empty.", errors.First("state"));
    }
    [Theory]
    [InlineData("required_if")]
    [InlineData("required_unless:other")]
    [InlineData("present_if:other")]
    [InlineData("missing_unless:other")]
    [InlineData("accepted_if:other")]
    public void MissingRuleParametersFailAtConstruction(string rule) =>
        Assert.Throws<ArgumentException>(() => new JsonValidator(new Dictionary<string, string> { ["value"] = rule }));
}
