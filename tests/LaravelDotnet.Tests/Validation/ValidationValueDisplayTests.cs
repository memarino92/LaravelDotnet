using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class ValidationValueDisplayTests
{
    [Fact]
    public void MembershipChoicesUseDisplayAliasesWithoutChangingAllowedValues()
    {
        // ValidationValidatorTest::testDisplayableValuesAreReplaced (in:5,300).
        var validator = new JsonValidator(new Dictionary<string, string> { ["type"] = "in:5,300" }, options =>
        {
            options.Messages.Add("in", ":attribute must be included in :values.");
            options.Values.Add("type", new Dictionary<string, string> { ["5"] = "Short", ["300"] = "Long" });
        });
        Assert.Equal("type must be included in Short, Long.", validator.Validate(Parse("{\"type\":\"4\"}")).First());
        Assert.Equal(0, validator.Validate(Parse("{\"type\":\"5\"}")).Count);
        Assert.True(validator.Validate(Parse("{\"type\":\"Short\"}")).Has("type"));
    }

    [Fact]
    public void ConditionalValuesUseAliasesInDefaultAndInlineMessages()
    {
        var rules = new Dictionary<string, string> { ["bar"] = "required_if:color,1" };
        void Configure(JsonValidationOptions options) => options.Values.Add("color", new Dictionary<string, string> { ["1"] = "red" });
        var input = Parse("{\"color\":\"1\",\"bar\":\"\"}");
        Assert.Equal("The bar field is required when color is red.", new JsonValidator(rules, Configure).Validate(input).First());
        var inline = new JsonValidator(rules, options => { Configure(options); options.Messages.Add("required_if", "when :other is :value, supply :attribute"); });
        Assert.Equal("when color is red, supply bar", inline.Validate(input).First());
    }

    [Fact]
    public void UnlessChoiceAliasesUseOriginalCsvParameterValues()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["bar"] = "required_unless:type,5,300" }, options =>
            options.Values.Add("type", new Dictionary<string, string> { ["5"] = "Short", ["300"] = "Long" }));
        Assert.Equal("The bar field is required unless type is in Short, Long.", validator.Validate(Parse("{\"type\":\"4\"}")).First());
    }

    [Theory]
    [InlineData("3", "3", "Rails")]
    [InlineData("true", "1", "Yes")]
    [InlineData("false", "0", "No")]
    [InlineData("null", "", "Nothing")]
    [InlineData("5.9", "5", "Truncated key")]
    [InlineData("\"5.9\"", "5.9", "String key")]
    public void InputAliasesUseScalarArrayKeys(string json, string key, string label)
    {
        // testInputValuesAreReplaced plus boolean/null/numeric PHP-key coverage.
        var validator = Failing("framework", options =>
        {
            options.Messages.Add("fail", ":input is invalid");
            options.Values.Add("framework", new Dictionary<string, string> { [key] = label });
        });
        Assert.Equal(label + " is invalid", validator.Validate(Parse("{\"framework\":" + json + "}")).First());
    }

    [Fact]
    public void WildcardRulesUseAliasesForTheirConcreteAttribute()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["rows.*.value"] = "required_if:rows.*.flag,1" }, options =>
        {
            options.Values.Add("rows.0.flag", new Dictionary<string, string> { ["1"] = "first row" });
            options.Values.Add("rows.*.flag", new Dictionary<string, string> { ["1"] = "literal star" });
        });
        var errors = validator.Validate(Parse("{\"rows\":[{\"flag\":1},{\"flag\":1}]}"));
        Assert.Equal("The rows.0.value field is required when rows.0.flag is first row.", errors.First("rows.0.value"));
        Assert.Equal("The rows.1.value field is required when rows.1.flag is 1.", errors.First("rows.1.value"));
    }

    [Fact]
    public void AffixAndForbiddenArrayMessagesUseAliases()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["code"] = "starts_with:pre", ["roles"] = "doesnt_contain:admin" }, options =>
        {
            options.Values.Add("code", new Dictionary<string, string> { ["pre"] = "the required prefix" });
            options.Values.Add("roles", new Dictionary<string, string> { ["admin"] = "administrator" });
        });
        var errors = validator.Validate(Parse("{\"code\":\"wrong\",\"roles\":[\"admin\"]}"));
        Assert.Equal("The code field must start with one of the following: the required prefix.", errors.First("code"));
        Assert.Equal("The roles field must not contain any of the following: administrator.", errors.First("roles"));
    }

    [Fact]
    public void ReplacersAreCalledAfterCommonPlaceholders()
    {
        // ValidationValidatorTest::testCustomReplacersAreCalled.
        var validator = new JsonValidator(new Dictionary<string, string> { ["name"] = "required" }, options =>
        {
            options.Messages.Add("required", ":Attribute foo bar");
            options.Replacers.Add("Required", context =>
            {
                Assert.Equal("name", context.Attribute); Assert.Equal("required", context.Rule); Assert.Empty(context.Parameters);
                return context.Message.Replace("bar", "taylor");
            });
        });
        Assert.Equal("Name foo taylor", validator.Validate(Parse("{\"name\":\"\"}")).First());
    }

    [Fact]
    public void ReplacersCanUseDisplayableAttributesAndInputData()
    {
        // testDisplayableAttributesAreReplacedInCustomReplacers.
        var validator = new JsonValidator(new Dictionary<string, string> { ["lastname"] = "alliteration:firstname" }, options =>
        {
            options.Attributes.Add("firstname", "Firstname"); options.Attributes.Add("lastname", "Lastname");
            options.Messages.Add("alliteration", ":attribute needs to begin with the same letter as :other");
            options.CustomRules.Add("alliteration", new JsonValidationRule(context =>
            {
                if (context.Value.GetString()![0] != context.GetValue(context.Parameters[0]!).GetString()![0]) context.Fail("invalid");
            }));
            options.Replacers.Add("alliteration", context =>
            {
                Assert.Equal("Bob", context.GetValue("firstname").GetString());
                return context.Message.Replace(":other", context.GetDisplayableAttribute(context.Parameters[0]!));
            });
        });
        Assert.Equal("Lastname needs to begin with the same letter as Firstname", validator.Validate(Parse("{\"firstname\":\"Bob\",\"lastname\":\"Smith\"}")).First());
    }

    [Fact]
    public void BuiltInReplacersAreBypassedWhenAnApplicationReplacerIsRegistered()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["amount"] = "numeric|min:5" }, options =>
        {
            options.Messages.Add("min", ":attribute needs :min");
            options.Replacers.Add("min", context =>
            {
                Assert.Equal("amount needs :min", context.Message); Assert.Equal(new[] { "5" }, context.Parameters);
                return context.Message;
            });
        });
        Assert.Equal("amount needs :min", validator.Validate(Parse("{\"amount\":3}")).First());
    }

    [Fact]
    public void DefaultTemplatesAlsoSupplyUnexpandedRuleParametersToReplacers()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["amount"] = "numeric|min:5" }, options =>
            options.Replacers.Add("min", context =>
            {
                Assert.Equal("The amount field must be at least :min.", context.Message);
                return context.Message.Replace(":min", context.Parameters[0]);
            }));
        Assert.Equal("The amount field must be at least 5.", validator.Validate(Parse("{\"amount\":3}")).First());
    }

    [Fact]
    public void ReplacerContextsReceiveBoundDependentParametersAndPositions()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["rows.*.amount"] = "gte:rows.*.minimum" }, options =>
        {
            options.Messages.Add("gte", "row :position needs :value");
            options.Values.Add("rows.0.minimum", new Dictionary<string, string> { ["10"] = "ten" });
            options.Replacers.Add("gte", context =>
            {
                Assert.Equal("rows.0.minimum", context.Parameters[0]); Assert.Equal("row 1 needs :value", context.Message);
                return context.Message.Replace(":value", context.GetDisplayableValue(context.Parameters[0]!, context.GetValue(context.Parameters[0]!)));
            });
        });
        Assert.Equal("row 1 needs ten", validator.Validate(Parse("{\"rows\":[{\"amount\":5,\"minimum\":10}]}")).First());
    }

    [Fact]
    public void InstanceMethodsCanProvideReplacers()
    {
        var service = new ReplacementService();
        var validator = new JsonValidator(new Dictionary<string, string> { ["name"] = "required" }, options =>
            options.Replacers.Add("required", service.Replace));
        Assert.Equal("replaced!", validator.Validate(Parse("{}")).First()); Assert.Equal(1, service.Calls);
    }

    private sealed class ReplacementService
    {
        public int Calls { get; private set; }
        public string Replace(JsonValidationMessageContext context) { Calls++; return "replaced!"; }
    }

    [Fact]
    public void ConfigurationIsDeeplySnapshottedAndContextsOwnTheirJson()
    {
        var aliases = new Dictionary<string, string> { ["1"] = "one" }; JsonValidationOptions? captured = null; JsonValidationMessageContext? received = null;
        var validator = Failing("value", options =>
        {
            captured = options; options.Values.Add("value", aliases); options.Messages.Add("fail", ":input");
            options.Replacers.Add("fail", context => { received = context; return context.Message; });
        });
        aliases["1"] = "changed"; Assert.NotNull(captured); captured.Replacers["fail"] = _ => "changed"; captured.Values.Clear();
        using (var document = JsonDocument.Parse("{\"value\":1}")) Assert.Equal("one", validator.Validate(document.RootElement).First());
        Assert.NotNull(received); Assert.Equal(1, received.Value.GetInt32()); Assert.Equal(1, received.Input.GetProperty("value").GetInt32());
        Assert.Equal("one", received.GetDisplayableValue("value", 1));
    }

    [Fact]
    public void ReplacerExceptionsPropagateBeforeAfterCallbacks()
    {
        var expected = new InvalidOperationException("replacement failed"); var after = false;
        var validator = new JsonValidator(new Dictionary<string, string> { ["name"] = "required" }, options =>
        {
            options.Replacers.Add("required", _ => throw expected); options.After.Add(_ => after = true);
        });
        Assert.Same(expected, Assert.Throws<InvalidOperationException>(() => validator.Validate(Parse("{}")))); Assert.False(after);
    }

    [Fact]
    public void LiteralKeysKeepSeparateValueAliasMaps()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { [@"literal\.key"] = "fail", ["literal.key"] = "fail" }, options =>
        {
            options.CustomRules.Add("fail", new JsonValidationRule(context => context.Fail(":input")));
            options.Values.Add(@"literal\.key", new Dictionary<string, string> { ["1"] = "literal" });
            options.Values.Add("literal.key", new Dictionary<string, string> { ["1"] = "nested" });
        });
        Assert.Equal(new[] { "literal", "nested" }, validator.Validate(Parse("{\"literal.key\":1,\"literal\":{\"key\":1}}")).Get("literal.key"));
    }

    [Fact]
    public void ReplacerHelpersResolveTheCurrentLiteralAttributeWithoutLosingItsPath()
    {
        var validator = Failing(@"literal\.key", options =>
        {
            options.Attributes.Add(@"literal\.key", "literal label");
            options.Values.Add(@"literal\.key", new Dictionary<string, string> { ["1"] = "literal value" });
            options.Replacers.Add("fail", context => context.GetDisplayableAttribute(context.Attribute) + ": " +
                context.GetDisplayableValue(context.Attribute, context.GetValue(context.Attribute)));
        });
        Assert.Equal("literal label: literal value", validator.Validate(Parse("{\"literal.key\":1,\"literal\":{\"key\":2}}")).First());
    }

    [Fact]
    public void ConditionalBooleanAliasesUseTheActualBooleanArrayKey()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["value"] = "required_if:subscribe,false" }, options =>
            options.Values.Add("subscribe", new Dictionary<string, string> { ["0"] = "not subscribed" }));
        Assert.Equal("The value field is required when subscribe is not subscribed.", validator.Validate(Parse("{\"subscribe\":false}")).First());
    }

    private static JsonValidator Failing(string attribute, Action<JsonValidationOptions> configure) =>
        new(new Dictionary<string, string> { [attribute] = "fail" }, options =>
        { options.CustomRules.Add("fail", new JsonValidationRule(context => context.Fail("invalid"))); configure(options); });
    private static JsonElement Parse(string json) => JsonSerializer.Deserialize<JsonElement>(json);
}
