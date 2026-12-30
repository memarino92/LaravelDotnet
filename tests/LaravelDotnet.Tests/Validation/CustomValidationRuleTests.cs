using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class CustomValidationRuleTests
{
    // ValidationValidatorTest::testCustomValidationObject (object and closure examples).
    [Theory]
    [InlineData("taylor", true)]
    [InlineData("adam", false)]
    public void ApplicationRulesValidateValuesAndSupplyTheirOwnMessages(string name, bool expected)
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["name"] = "expected_name" }, options =>
            options.CustomRules.Add("ExpectedName", new JsonValidationRule(context =>
            {
                if (context.Value.GetString() != "taylor") context.Fail(":attribute must be taylor");
            })));
        var errors = validator.Validate(JsonSerializer.SerializeToElement(new { name }));
        Assert.Equal(expected, errors.Count == 0);
        if (!expected) Assert.Equal("name must be taylor", errors.First());
    }

    [Fact]
    public void CustomRulesSupportMultipleMessagesAndConcreteWildcardAttributes()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["states.*"] = "island" }, options =>
            options.CustomRules.Add("island", new JsonValidationRule(context =>
            {
                if (context.Value.GetString() is not ("AK" or "HI"))
                {
                    context.Fail(":attribute must be AK or HI");
                    context.Fail("choose an island state");
                    context.Fail("choose an island state");
                }
            })));
        var errors = validator.Validate(Parse("{\"states\":[\"AR\",\"HI\",\"TX\"]}"));
        Assert.Equal(new[] { "states.0", "states.2" }, errors.Keys);
        Assert.Equal(new[] { "states.0 must be AK or HI", "choose an island state" }, errors.Get("states.0"));
        Assert.Equal(4, errors.Count);
    }

    [Theory]
    [InlineData("{}", "custom", false)]
    [InlineData("{\"value\":\"\"}", "custom", false)]
    [InlineData("{\"value\":\"   \"}", "custom", false)]
    [InlineData("{\"value\":null}", "nullable|custom", false)]
    [InlineData("{\"value\":null}", "custom", true)]
    [InlineData("{\"value\":0}", "custom", true)]
    [InlineData("{\"value\":false}", "custom", true)]
    [InlineData("{\"value\":[]}", "custom", true)]
    public void OrdinaryRulesUseLaravelMissingBlankAndNullableBehavior(string input, string rule, bool runs)
    {
        var count = 0;
        var validator = new JsonValidator(new Dictionary<string, string> { ["value"] = rule }, options =>
            options.CustomRules.Add("custom", new JsonValidationRule(_ => count++)));
        Assert.Equal(0, validator.Validate(Parse(input)).Count);
        Assert.Equal(runs ? 1 : 0, count);
    }

    [Theory]
    [InlineData("{}", "custom", JsonValueKind.Undefined, true)]
    [InlineData("{\"value\":\"\"}", "custom", JsonValueKind.String, true)]
    [InlineData("{\"value\":null}", "nullable|custom", JsonValueKind.Null, true)]
    [InlineData("{}", "sometimes|custom", JsonValueKind.Undefined, false)]
    public void ImplicitRulesRunForMissingAndEmptyValuesExceptSometimes(string input, string rule, JsonValueKind kind, bool runs)
    {
        var count = 0;
        var validator = new JsonValidator(new Dictionary<string, string> { ["value"] = rule }, options =>
            options.CustomRules.Add("custom", new JsonValidationRule(context =>
            {
                count++; Assert.Equal(kind, context.Value.ValueKind); context.Fail(":attribute is mandatory");
            }, implicitRule: true)));
        Assert.Equal(runs, validator.Validate(Parse(input)).Has("value"));
        Assert.Equal(runs ? 1 : 0, count);
    }

    [Fact]
    public void DataAwareRulesReceiveLiteralKeysAndCurrentInput()
    {
        // testCustomValidationObjectWithDotKeysIsCorrectlyPassedValue and DataAwareRule examples.
        var validator = new JsonValidator(new Dictionary<string, string> { ["foo"] = "inspect" }, options =>
            options.CustomRules.Add("inspect", new JsonValidationRule(context =>
            {
                Assert.Equal("baz", context.Value.GetProperty("foo.bar").GetString());
                Assert.Equal("baz", context.GetValue(@"foo.foo\.bar").GetString());
                Assert.Equal(JsonValueKind.Undefined, context.GetValue("missing").ValueKind);
                Assert.Equal("allow", context.Input.GetProperty("mode").GetString());
            })));
        Assert.Equal(0, validator.Validate(Parse("{\"foo\":{\"foo.bar\":\"baz\"},\"mode\":\"allow\"}")).Count);
    }

    [Fact]
    public void DependentParametersBindToCorrespondingWildcardRows()
    {
        // testCustomDependentValidators: a callback can inspect the concrete row and referenced data.
        var parameters = new List<string?>();
        var validator = new JsonValidator(new Dictionary<string, string> { ["*.name"] = "dependent_rule:*.age" }, options =>
            options.CustomRules.Add("dependent_rule", new JsonValidationRule(context =>
            {
                parameters.Add(context.Parameters[0]);
                if (context.GetValue(context.Parameters[0]!).GetInt32() < 18) context.Fail(":attribute requires an adult");
            }, dependent: true)));
        var errors = validator.Validate(Parse("[{\"name\":\"Jamie\",\"age\":27},{\"name\":\"Taylor\",\"age\":17}]"));
        Assert.Equal(new[] { "0.age", "1.age" }, parameters);
        Assert.Equal(new[] { "1.name" }, errors.Keys);
        Assert.Equal("1.name requires an adult", errors.First());
    }

    [Fact]
    public void DependentParametersRetainEscapedLiteralNames()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["rows.*.name"] = @"custom:rows.*.literal\.key" }, options =>
            options.CustomRules.Add("custom", new JsonValidationRule(context =>
            {
                Assert.Equal(@"rows.0.literal\.key", context.Parameters[0]);
                Assert.Equal(27, context.GetValue(context.Parameters[0]!).GetInt32());
            }, dependent: true)));
        Assert.Equal(0, validator.Validate(Parse("{\"rows\":[{\"name\":\"Jamie\",\"literal.key\":27}]}")).Count);
    }

    [Fact]
    public void OrdinaryParametersPreserveCsvValuesAndDoNotExpandWildcards()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["value"] = "custom:\"a,b\",,\"\",*.age" }, options =>
            options.CustomRules.Add("custom", new JsonValidationRule(context =>
                Assert.Equal(new string?[] { "a,b", null, "", "*.age" }, context.Parameters))));
        Assert.Equal(0, validator.Validate(Parse("{\"value\":1}")).Count);
    }

    [Theory]
    [InlineData("custom|later", 1)]
    [InlineData("bail|custom|later", 0)]
    [InlineData("exclude|custom|later", 0)]
    public void CustomFailuresParticipateInBailAndExclusions(string rules, int laterCalls)
    {
        var later = 0;
        var validator = new JsonValidator(new Dictionary<string, string> { ["value"] = rules }, options =>
        {
            options.CustomRules.Add("custom", new JsonValidationRule(context => context.Fail("invalid")));
            options.CustomRules.Add("later", new JsonValidationRule(_ => later++));
        });
        var errors = validator.Validate(Parse("{\"value\":1}"));
        Assert.Equal(!rules.StartsWith("exclude", StringComparison.Ordinal), errors.Has("value"));
        Assert.Equal(laterCalls, later);
    }

    [Fact]
    public void CustomErrorsReachAfterCallbacksAndThrowingEntryPoints()
    {
        var after = 0;
        var validator = new JsonValidator(new Dictionary<string, string> { ["value"] = "custom", ["other"] = "required" }, options =>
        {
            options.StopOnFirstFailure = true;
            options.CustomRules.Add("custom", new JsonValidationRule(context => context.Fail("invalid")));
            options.After.Add(context => { after++; Assert.Equal(new[] { "value" }, context.Errors.Keys); });
        });
        var exception = Assert.Throws<ValidationException>(() => validator.Validated(Parse("{\"value\":1}")));
        Assert.Equal(new[] { "invalid" }, exception.Errors["value"]); Assert.Equal(1, after);
    }

    [Fact]
    public void CapturedContextsOwnDataAndRegistrationsAreSnapshotted()
    {
        JsonValidationOptions? configuration = null; var contexts = new List<JsonFieldValidationContext>();
        var validator = new JsonValidator(new Dictionary<string, string> { [@"literal\.key"] = "custom" }, options =>
        {
            configuration = options;
            options.CustomRules.Add("custom", new JsonValidationRule(contexts.Add));
        });
        Assert.NotNull(configuration); configuration.CustomRules.Clear();
        using (var input = JsonDocument.Parse("{\"literal.key\":{\"nested\":1}}"))
            Assert.Equal(0, validator.Validate(input.RootElement).Count);
        Assert.Equal(0, validator.Validate(Parse("{\"literal.key\":{\"nested\":2}}")).Count);
        Assert.Equal(2, contexts.Count);
        Assert.Equal("literal.key", contexts[0].Attribute);
        Assert.Equal(1, contexts[0].Value.GetProperty("nested").GetInt32());
        Assert.Equal(2, contexts[1].Value.GetProperty("nested").GetInt32());
        Assert.NotSame(contexts[0].Errors, contexts[1].Errors);
    }

    [Fact]
    public void CallbackExceptionsPropagate()
    {
        var expected = new InvalidOperationException("application rule failed");
        var validator = new JsonValidator(new Dictionary<string, string> { ["value"] = "custom" }, options =>
            options.CustomRules.Add("custom", new JsonValidationRule(_ => throw expected)));
        Assert.Same(expected, Assert.Throws<InvalidOperationException>(() => validator.Validate(Parse("{\"value\":1}"))));
    }

    private static JsonElement Parse(string json) => JsonSerializer.Deserialize<JsonElement>(json);
}
