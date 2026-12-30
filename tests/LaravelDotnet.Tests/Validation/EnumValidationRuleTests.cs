using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// ValidationEnumRuleTest and its Fixtures/Enums.php at the pinned Laravel revision.
public sealed class EnumValidationRuleTests
{
    public enum StringStatus { [JsonStringEnumMemberName("pending")] Pending, [JsonStringEnumMemberName("done")] Done }
    public enum IntegerStatus { Pending = 1, Done = 2 }
    public enum PureEnum { One, Two }

    [Theory]
    [InlineData("pending", true)]
    [InlineData("done", true)]
    [InlineData("finished", false)]
    [InlineData("DONE", false)]
    public void StringBackingValuesAreCaseSensitive(string input, bool expected)
        => Assert.Equal(expected, new EnumValidationRule<StringStatus>().Passes(input));

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData("1", true)]
    [InlineData("2", true)]
    [InlineData("abc", false)]
    [InlineData(10, false)]
    [InlineData(null, false)]
    public void IntegerEnumsAcceptCastableBackingValues(object? input, bool expected)
        => Assert.Equal(expected, new EnumValidationRule<IntegerStatus>().Passes(input));

    [Fact]
    public void TypedEnumInstancesPassAndOtherEnumTypesFail()
    {
        Assert.True(new EnumValidationRule<StringStatus>().Passes(StringStatus.Done));
        Assert.True(new EnumValidationRule<PureEnum>().Passes(PureEnum.One));
        Assert.False(new EnumValidationRule<PureEnum>().Passes("One"));
        Assert.False(new EnumValidationRule<IntegerStatus>().Passes(PureEnum.One));
        Assert.False(new EnumValidationRule<IntegerStatus>().Passes((IntegerStatus)99));
        Assert.False(new EnumValidationRule<StringStatus>().Passes(10));
        Assert.False(new EnumValidationRule<StringStatus>().Passes(null));
        Assert.False(new EnumValidationRule<IntegerStatus>().Passes(new[] { 1, 2 }));
    }

    public static IEnumerable<object[]> RestrictionCases()
    {
        yield return [IntegerStatus.Done, new[] { IntegerStatus.Done }, true];
        yield return [IntegerStatus.Done, new[] { IntegerStatus.Done, IntegerStatus.Pending }, true];
        yield return [IntegerStatus.Done, new List<IntegerStatus> { IntegerStatus.Done, IntegerStatus.Pending }, true];
        yield return [IntegerStatus.Done, new HashSet<IntegerStatus> { IntegerStatus.Done, IntegerStatus.Pending }, true];
        yield return [1, new[] { IntegerStatus.Done, IntegerStatus.Pending }, true];
        yield return [2, new[] { IntegerStatus.Pending }, false];
    }

    [Theory]
    [MemberData(nameof(RestrictionCases))]
    public void OnlyAcceptsListedCases(object value, IEnumerable<IntegerStatus> only, bool expected)
        => Assert.Equal(expected, new EnumValidationRule<IntegerStatus>().Only(only).Passes(value));

    [Theory]
    [MemberData(nameof(RestrictionCases))]
    public void ExceptRejectsListedCases(object value, IEnumerable<IntegerStatus> except, bool rejected)
        => Assert.Equal(!rejected, new EnumValidationRule<IntegerStatus>().Except(except).Passes(value));

    [Fact]
    public void NonemptyOnlyTakesPrecedenceOverExceptAndEmptyListsAllowAllCases()
    {
        Assert.True(new EnumValidationRule<PureEnum>().Only(PureEnum.One).Except(PureEnum.One).Passes(PureEnum.One));
        Assert.True(new EnumValidationRule<PureEnum>().Only([]).Except([]).Passes(PureEnum.Two));
        Assert.False(new EnumValidationRule<PureEnum>().Only([]).Except(PureEnum.One).Passes(PureEnum.One));
    }

    [Theory]
    [InlineData("\"pending\"", "status", true)]
    [InlineData("\"finished\"", "status", false)]
    [InlineData("10", "status", false)]
    [InlineData("null", "status", false)]
    [InlineData("null", "nullable|status", true)]
    [InlineData("[]", "status", false)]
    [InlineData("{}", "status", false)]
    public void JsonRulesUseLaravelMessagesAndNullableBehavior(string json, string declaration, bool expected)
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["status"] = declaration }, options =>
            options.CustomRules.Add("status", JsonValidationRule.Enum<StringStatus>()));
        var errors = validator.Validate(Parse("{\"status\":" + json + "}"));
        Assert.Equal(expected, errors.Count == 0);
        if (!expected) Assert.Equal("The selected status is invalid.", errors.First());
    }

    [Fact]
    public void FactoryRestrictionsAndConditionalWildcardRegistrationsWorkTogether()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["rows.*.status"] = "required" }, options =>
        {
            options.CustomRules.Add("status", JsonValidationRule.Enum<IntegerStatus>(only: [IntegerStatus.Pending]));
            options.Sometimes("rows.*.status", "status", _ => true);
        });
        var errors = validator.Validate(Parse("{\"rows\":[{\"status\":\"1\"},{\"status\":2}]}"));
        Assert.Equal(new[] { "rows.1.status" }, errors.Keys);
        Assert.Equal("The selected rows.1.status is invalid.", errors.First());
    }

    [Fact]
    public void RuleAndRestrictionInputsAreSnapshottedForJsonValidation()
    {
        var values = new[] { IntegerStatus.Pending };
        var builder = new EnumValidationRule<IntegerStatus>().Only(values);
        var rule = builder.ToJsonRule();
        values[0] = IntegerStatus.Done;
        builder.Only(IntegerStatus.Done);
        var validator = new JsonValidator(new Dictionary<string, string> { ["status"] = "status" }, options => options.CustomRules.Add("status", rule));
        Assert.Equal(0, validator.Validate(Parse("{\"status\":1}")).Count);
        Assert.True(validator.Validate(Parse("{\"status\":2}")).Has("status"));
    }

    [Fact]
    public void CustomMessagesSupportTheConcreteAttribute()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["status"] = "status" }, options =>
            options.CustomRules.Add("status", new EnumValidationRule<StringStatus>().ToJsonRule("Please choose a valid :attribute.")));
        Assert.Equal("Please choose a valid status.", validator.Validate(Parse("{\"status\":\"invalid\"}")).First());
    }

    [Fact]
    public void StringRepresentationQuotesAllowedBackingValues()
    {
        Assert.Equal("in:\"pending\",\"done\"", new EnumValidationRule<StringStatus>().ToString());
        Assert.Equal("in:\"pending\"", new EnumValidationRule<StringStatus>().Only(StringStatus.Pending).ToString());
        Assert.Equal("in:\"done\"", new EnumValidationRule<StringStatus>().Except(StringStatus.Pending).ToString());
        Assert.Equal("in:\"done\",\"pending\"", new EnumValidationRule<StringStatus>().Only(StringStatus.Done, StringStatus.Pending).ToString());
        Assert.Equal("in:\"pending\"", new EnumValidationRule<StringStatus>().Only(StringStatus.Pending).Except(StringStatus.Pending).ToString());
        Assert.Equal("in:", new EnumValidationRule<StringStatus>().Except(StringStatus.Pending, StringStatus.Done).ToString());
    }

    private enum Reordered { First = 10, Second = 1 }
    private enum Quoted { [JsonStringEnumMemberName("a,b")] Comma, [JsonStringEnumMemberName("say \"yes\"")] Quote }

    [Fact]
    public void StringRepresentationPreservesDeclarationOrderAndCsvQuotes()
    {
        Assert.Equal("in:\"10\",\"1\"", new EnumValidationRule<Reordered>().ToString());
        var declaration = new EnumValidationRule<Quoted>().ToString();
        Assert.Equal("in:\"a,b\",\"say \"\"yes\"\"\"", declaration);
        var validator = new JsonValidator(new Dictionary<string, string> { ["value"] = declaration });
        Assert.Equal(0, validator.Validate(JsonSerializer.SerializeToElement(new { value = "a,b" })).Count);
        Assert.Equal(0, validator.Validate(JsonSerializer.SerializeToElement(new { value = "say \"yes\"" })).Count);
    }

    [Fact]
    public void RestrictionsMustReferToDeclaredCases()
    {
        Assert.Throws<ArgumentException>(() => new EnumValidationRule<IntegerStatus>().Only((IntegerStatus)99));
        Assert.Throws<ArgumentException>(() => new EnumValidationRule<IntegerStatus>().Except((IntegerStatus)99));
    }

    private static JsonElement Parse(string json) => JsonSerializer.Deserialize<JsonElement>(json);
}
