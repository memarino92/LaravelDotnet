using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// Pinned ValidationAnyOfRuleTest; existing integer/UUID rules replace email alternatives until email is ported.
public sealed class AnyOfValidationRuleTests
{
    [Theory]
    [InlineData("{\"id\":12}", false)]
    [InlineData("{}", false)]
    [InlineData("{\"id\":\"3c8ff5cb-4bc1-457b-a477-1833c477b254\"}", false)]
    [InlineData("{\"id\":null}", true)]
    [InlineData("{\"id\":\"\"}", false)]
    [InlineData("{\"id\":\"abc\"}", true)]
    public void ScalarAlternativesFollowNonimplicitPresenceRules(string json, bool fails)
    {
        using var input = JsonDocument.Parse(json);
        var rule = new AnyOfValidationRule("required|uuid:4", "required|integer");
        Assert.Equal(fails, Validator("id", "choice", rule).Validate(input.RootElement).Has("id"));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"id\":\"\"}")]
    public void RequiredMustBeDeclaredOnOuterField(string json)
    {
        using var input = JsonDocument.Parse(json);
        var validator = Validator("id", "required|choice", new AnyOfValidationRule("integer", "uuid:4"));
        Assert.True(validator.Validate(input.RootElement).Has("id"));
    }

    [Theory]
    [InlineData("{\"x\":1}", true)]
    [InlineData("\"long_username\"", false)]
    [InlineData("\"short\"", true)]
    public void ObjectValuesAgainstPlainRulesStayWhole(string value, bool fails)
    {
        using var input = JsonDocument.Parse("{\"data\":" + value + "}");
        var rule = new AnyOfValidationRule("string|alpha_dash|min:6", "integer");
        Assert.Equal(fails, Validator("data", "choice", rule).Validate(input.RootElement).Has("data"));
        Assert.False(Validator("data", "choice", new AnyOfValidationRule("string", "array")).Validate(input.RootElement).Has("data"));
    }

    [Theory]
    [InlineData("{\"type\":\"url\",\"url\":\"http://laravel.com\"}", false)]
    [InlineData("{\"type\":\"url\",\"url\":\"not-a-url\"}", true)]
    [InlineData("{\"type\":\"number\",\"number\":42}", false)]
    [InlineData("{\"type\":\"number\",\"number\":\"abc\"}", true)]
    [InlineData("{\"type\":\"number\",\"url\":\"http://laravel.com\"}", true)]
    [InlineData("{\"type\":\"unknown\",\"number\":42}", true)]
    public void ValidatesTaggedUnionShapes(string value, bool fails)
    {
        var rule = new AnyOfValidationRule()
            .Or(new Dictionary<string, string> { ["type"] = "required|in:url", ["url"] = "required|url:http,https" })
            .Or(new Dictionary<string, string> { ["type"] = "required|in:number", ["number"] = "required|integer" });
        using var input = JsonDocument.Parse("{\"data\":" + value + "}");
        var errors = Validator("data", "choice", rule).Validate(input.RootElement);
        Assert.Equal(fails, errors.Has("data"));
        if (fails)
        {
            Assert.Equal(1, errors.Count);
            Assert.Equal("The data field is invalid.", errors.First("data"));
        }
    }

    [Theory]
    [InlineData("[{\"birth\":{\"year\":12}}]", false)]
    [InlineData("[{\"birth\":\"foobarbazqux\"},{\"birth\":{\"year\":12}}]", false)]
    [InlineData("[{\"birth\":\"foobar\"},{\"birth\":{\"year\":12}}]", true)]
    [InlineData("[{\"birth\":{\"month\":12}}]", true)]
    [InlineData("[{\"age\":12}]", true)]
    public void WildcardsChooseBranchesPerValue(string persons, bool fails)
    {
        using var input = JsonDocument.Parse("{\"persons\":" + persons + "}");
        var rule = new AnyOfValidationRule("required|min:10").Or(new Dictionary<string, string> { ["year"] = "required|integer" });
        Assert.Equal(fails, Validator("persons.*.birth", "required|choice", rule).Validate(input.RootElement).Count > 0);
    }

    [Fact]
    public void BranchesSnapshotRulesAndShortCircuitAndUseCanonicalMessageNames()
    {
        var shape = new Dictionary<string, string> { ["name"] = "required" };
        var rule = new AnyOfValidationRule().Or(shape);
        shape["name"] = "prohibited";
        var compiled = rule.ToJsonRule();
        rule.Or("integer");
        using var value = JsonDocument.Parse("{\"data\":12}");
        var validator = new JsonValidator(new Dictionary<string, string> { ["data"] = "choice" }, options =>
        {
            options.CustomRules["choice"] = compiled;
            options.Messages["data.any_of"] = "Choose a valid :attribute.";
        });
        Assert.Equal("Choose a valid data.", validator.Validate(value.RootElement).First("data"));
        using var named = JsonDocument.Parse("{\"data\":{\"name\":\"Taylor\"}}");
        Assert.Equal(0, validator.Validate(named.RootElement).Count);
        var calls = 0;
        var shortCircuit = new AnyOfValidationRule("integer", "probe").ToJsonRule(options =>
            options.CustomRules["probe"] = new JsonValidationRule(_ => calls++));
        var accept = new JsonValidator(new Dictionary<string, string> { ["data"] = "choice" }, options => options.CustomRules["choice"] = shortCircuit);
        Assert.Equal(0, accept.Validate(value.RootElement).Count);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void EmptyAlternativesFailAndNestedCustomRulesCanBeConfigured()
    {
        using var input = JsonDocument.Parse("{\"data\":{\"identifier\":1}}");
        Assert.True(Validator("data", "choice", new AnyOfValidationRule()).Validate(input.RootElement).Has("data"));
        var inner = new AnyOfValidationRule("integer", "uuid:4").ToJsonRule();
        var outer = new AnyOfValidationRule().Or(new Dictionary<string, string> { ["identifier"] = "required|identifier_choice" })
            .ToJsonRule(options => options.CustomRules["identifier_choice"] = inner);
        var validator = new JsonValidator(new Dictionary<string, string> { ["data"] = "choice" }, options => options.CustomRules["choice"] = outer);
        Assert.Equal(0, validator.Validate(input.RootElement).Count);
    }

    private static JsonValidator Validator(string attribute, string declaration, AnyOfValidationRule rule) =>
        new(new Dictionary<string, string> { [attribute] = declaration }, options => options.CustomRules["choice"] = rule.ToJsonRule());
}
