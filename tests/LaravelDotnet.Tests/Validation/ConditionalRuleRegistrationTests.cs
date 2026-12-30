using System.Text.Json;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class ConditionalRuleRegistrationTests
{
    // ValidationValidatorTest::testSometimesAddingRules.
    [Theory]
    [InlineData("foo", false, true)]
    [InlineData("foo", true, false)]
    [InlineData("bar", false, false)]
    public void AppendsRulesWhenTheInputPredicateMatches(string value, bool confirmed, bool fails)
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["x"] = "required" }, options =>
            options.Sometimes("x", "confirmed", context => context.Input.GetProperty("x").GetString() == "foo"));
        var input = JsonSerializer.SerializeToElement(confirmed ? new Dictionary<string, string> { ["x"] = value, ["x_confirmation"] = value } : new() { ["x"] = value });
        Assert.Equal(fails, validator.Validate(input).Has("x"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ConditionalRulesCanAddAnOtherwiseUnruledMissingField(bool matches)
    {
        var calls = 0;
        var validator = new JsonValidator(new Dictionary<string, string>(), options => options.Sometimes("x", "required", context =>
        {
            calls++; Assert.Equal("x", context.Attribute);
            Assert.Equal(JsonValueKind.Undefined, context.Item.ValueKind);
            Assert.Equal(JsonValueKind.Undefined, context.Value.ValueKind);
            return matches;
        }));
        Assert.Equal(matches, validator.Validate(Parse("{}")).Has("x")); Assert.Equal(1, calls);
    }

    [Fact]
    public void UnselectedRulesDoNotExposeFieldsInValidatedOutput()
    {
        // testValidateReturnsValidatedData and nested/child/array variants.
        var validator = new JsonValidator(new Dictionary<string, string> { ["nested.*.bar"] = "required" }, options =>
            options.Sometimes("nested.*.type", "required", _ => false));
        var values = validator.Validated(Parse("""{"nested":[{"bar":"baz","with":"extras","type":"admin"},{"bar":"baz2","type":"admin"}]}"""));
        Assert.Equal("baz", Arr.Get(values, "nested.0.bar")); Assert.Equal("baz2", Arr.Get(values, "nested.1.bar"));
        Assert.False(Arr.Has(values, "nested.0.type")); Assert.False(Arr.Has(values, "nested.1.type")); Assert.False(Arr.Has(values, "nested.0.with"));
    }

    [Fact]
    public void ASelectedRuleAddsItsFieldToValidatedOutput()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["first"] = "required" }, options =>
        {
            options.Sometimes("preferred", "required", _ => true);
            options.Sometimes("type", "required", _ => false);
        });
        var values = validator.Safe(Parse("{\"first\":\"john\",\"preferred\":\"john\",\"last\":\"doe\",\"type\":\"admin\"}"));
        Assert.Equal(new[] { "first", "preferred" }, values.Keys());
    }

    // Item-aware cases from testItemAwareSometimesAddingRules: root, nested and terminal wildcards.
    [Theory]
    [InlineData("users", "{\"users\":[{\"name\":\"Taylor\"},{\"name\":\"Abigail\"}]}", "users", JsonValueKind.Array, 1)]
    [InlineData("company.users", "{\"company\":{\"users\":[{\"name\":\"Taylor\"}]}}", "company.users", JsonValueKind.Object, 1)]
    [InlineData("company.*", "{\"company\":{\"users\":[{\"name\":\"Taylor\"}]}}", "company.users", JsonValueKind.Array, 1)]
    [InlineData("users.*", "{\"users\":[{\"name\":\"Taylor\"},{\"name\":\"Abigail\"}]}", "users.0", JsonValueKind.Object, 2)]
    [InlineData("company.users.*", "{\"company\":{\"users\":[{\"name\":\"Taylor\"}]}}", "company.users.0", JsonValueKind.Object, 1)]
    [InlineData("company.*.*", "{\"company\":{\"users\":[{\"name\":\"Taylor\"}]}}", "company.users.0", JsonValueKind.Object, 1)]
    [InlineData("user.profile.value", "{\"user\":{\"profile\":{\"type\":\"email\",\"value\":\"test@test.com\"}}}", "user.profile.value", JsonValueKind.Object, 1)]
    [InlineData("user.*.value", "{\"user\":{\"profile\":{\"type\":\"email\",\"value\":\"test@test.com\"}}}", "user.profile.value", JsonValueKind.Object, 1)]
    [InlineData("attendee.*", "{\"attendee\":{\"name\":\"Taylor\",\"title\":\"Creator of Laravel\",\"type\":\"Developer\"}}", "attendee.name", JsonValueKind.String, 3)]
    public void PredicatesReceiveTheExpectedItem(string pattern, string json, string firstAttribute, JsonValueKind itemKind, int count)
    {
        var contexts = new List<JsonConditionalValidationContext>();
        var validator = new JsonValidator(new Dictionary<string, string>(), options => options.Sometimes(pattern, "required", context =>
        { contexts.Add(context); return true; }));
        Assert.Equal(0, validator.Validate(Parse(json)).Count);
        Assert.Equal(count, contexts.Count); Assert.Equal(firstAttribute, contexts[0].Attribute);
        Assert.All(contexts, context => Assert.Equal(itemKind, context.Item.ValueKind));
        if (pattern is "user.profile.value" or "user.*.value") Assert.Equal("email", contexts[0].Item.GetProperty("type").GetString());
    }

    [Theory]
    [InlineData("profiles.*.value", "{\"profiles\":[{\"type\":\"email\"},{\"type\":\"string\"}]}", "profiles.0.value")]
    [InlineData("users.profiles.*.value", "{\"users\":{\"profiles\":[{\"type\":\"email\"},{\"type\":\"string\"}]}}", "users.profiles.0.value")]
    [InlineData("users.*.*.value", "{\"users\":{\"profiles\":[{\"type\":\"email\"},{\"type\":\"string\"}]}}", "users.profiles.0.value")]
    public void MissingValuesCanBeRequiredBasedOnTheirWildcardRow(string pattern, string json, string errorKey)
    {
        var validator = new JsonValidator(new Dictionary<string, string>(), options => options.Sometimes(pattern, "required", context =>
        {
            Assert.Equal(JsonValueKind.Undefined, context.Value.ValueKind);
            return context.Item.GetProperty("type").GetString() == "email";
        }));
        Assert.Equal(new[] { errorKey }, validator.Validate(Parse(json)).Keys);
    }

    [Fact]
    public void OneRegistrationCanTargetSeveralAttributesAndAppendSeveralRules()
    {
        var seen = new List<string>();
        var validator = new JsonValidator(new Dictionary<string, string>(), options => options.Sometimes(["x", "y"], "required|integer", context =>
        { seen.Add(context.Attribute); return true; }));
        var errors = validator.Validate(Parse("{\"x\":\"wrong\"}"));
        Assert.Equal(new[] { "x", "y" }, seen); Assert.Equal(new[] { "x", "y" }, errors.Keys);
        Assert.Equal("The x field must be an integer.", errors.First("x")); Assert.Equal("The y field is required.", errors.First("y"));
    }

    [Fact]
    public void ConditionalReferencesBindEvenWhenMergingWithExplicitBaseFields()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["rows.0.max"] = "numeric", ["rows.*.min"] = "numeric" }, options =>
            options.Sometimes("rows.*.max", "gte:rows.*.min", _ => true));
        var errors = validator.Validate(Parse("{\"rows\":[{\"min\":10,\"max\":5},{\"min\":10,\"max\":15}]}"));
        Assert.Equal(new[] { "rows.0.max" }, errors.Keys);
        Assert.Equal("The rows.0.max field must be greater than or equal to rows.0.min.", errors.First());
    }

    [Fact]
    public void ConditionalBailAndNullableAffectTheCombinedFieldRules()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["rows.*.value"] = "integer|min:5" }, options =>
        {
            options.Sometimes("rows.*.value", "bail", context => context.Attribute == "rows.0.value");
            options.Sometimes("rows.*.value", "nullable", context => context.Value.ValueKind == JsonValueKind.Null);
        });
        var errors = validator.Validate(Parse("{\"rows\":[{\"value\":\"abc\"},{\"value\":\"abc\"},{\"value\":null}]}"));
        Assert.Single(errors.Get("rows.0.value")); Assert.Equal(2, errors.Get("rows.1.value").Length); Assert.False(errors.Has("rows.2.value"));
    }

    [Fact]
    public void BooleanMetadataIsAddedOnlyForRowsWhosePredicateMatches()
    {
        var validator = new JsonValidator(new Dictionary<string, string>
        {
            ["rows.*.flag"] = "", ["rows.*.value"] = "required_if:rows.*.flag,false"
        }, options => options.Sometimes("rows.*.flag", "boolean", context => context.Item.GetProperty("typed").GetBoolean()));
        var errors = validator.Validate(Parse("{\"rows\":[{\"flag\":\"0\",\"typed\":true},{\"flag\":\"0\",\"typed\":false}]}"));
        Assert.Equal(new[] { "rows.0.value" }, errors.Keys);
    }

    [Fact]
    public void ConditionalDistinctRetainsItsWildcardCandidateScope()
    {
        var validator = new JsonValidator(new Dictionary<string, string>(), options =>
            options.Sometimes("rows.*.value", "distinct:strict", context => context.Item.GetProperty("check").GetBoolean()));
        var errors = validator.Validate(Parse("{\"rows\":[{\"value\":1,\"check\":true},{\"value\":1,\"check\":false}]}"));
        Assert.Equal(new[] { "rows.0.value" }, errors.Keys);
    }

    [Fact]
    public void ConditionalCustomDependentRulesReceiveBoundReferences()
    {
        var seen = new List<string?>();
        var validator = new JsonValidator(new Dictionary<string, string> { ["rows.0.value"] = "integer" }, options =>
        {
            options.Sometimes("rows.*.value", "compare:rows.*.minimum", _ => true);
            options.CustomRules.Add("compare", new JsonValidationRule(context =>
            {
                seen.Add(context.Parameters[0]);
                if (context.Value.GetInt32() < context.GetValue(context.Parameters[0]!).GetInt32()) context.Fail("too small");
            }, dependent: true));
        });
        var errors = validator.Validate(Parse("{\"rows\":[{\"value\":1,\"minimum\":2},{\"value\":3,\"minimum\":2}]}"));
        Assert.Equal(new[] { "rows.0.minimum", "rows.1.minimum" }, seen); Assert.Equal(new[] { "rows.0.value" }, errors.Keys);
    }

    [Fact]
    public void ConditionalExclusionsAndResultsDoNotLeakAcrossRuns()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["value"] = "integer", ["secret"] = "string" }, options =>
            options.Sometimes("secret", "exclude", context => context.GetValue("hide").GetBoolean()));
        var hidden = Parse("{\"value\":1,\"secret\":\"hidden\",\"hide\":true}");
        Assert.False(validator.Safe(hidden).Has("secret"));
        Assert.Equal("visible", validator.Safe(Parse("{\"value\":2,\"secret\":\"visible\",\"hide\":false}")).String("secret"));
        Assert.False(validator.Safe(hidden).Has("secret"));
    }

    [Theory]
    [InlineData("{\"users\":null}")]
    [InlineData("{}")]
    public void FalsePredicatesAndEmptyWildcardExpansionsAddNoRules(string input)
    {
        var calls = 0;
        var validator = new JsonValidator(new Dictionary<string, string> { ["users.*.name"] = "required|string" }, options =>
        {
            options.Sometimes("users", "array", context => context.Item.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined));
            options.Sometimes("users.*.name", "confirmed", _ => { calls++; return true; });
        });
        Assert.Empty(validator.Validated(Parse(input))); Assert.Equal(0, calls);
    }

    [Fact]
    public void ExplicitAndWildcardBaseRulesMergeBeforeConditionalRules()
    {
        var calls = 0;
        var validator = new JsonValidator(new Dictionary<string, string> { ["rows.0.value"] = "bail", ["rows.*.value"] = "integer|custom" }, options =>
            options.CustomRules.Add("custom", new JsonValidationRule(_ => calls++)));
        var errors = validator.Validate(Parse("{\"rows\":[{\"value\":\"bad\"},{\"value\":1}]}"));
        Assert.Equal(new[] { "rows.0.value" }, errors.Keys); Assert.Equal(1, calls);
    }

    [Fact]
    public void ContextsOwnTheirInputAndConfigurationIsSnapshotted()
    {
        JsonValidationOptions? captured = null; var names = new[] { @"literal\.key" }; var contexts = new List<JsonConditionalValidationContext>();
        var validator = new JsonValidator(new Dictionary<string, string>(), options =>
        {
            captured = options;
            options.Sometimes(names, "required", context => { contexts.Add(context); return true; });
        });
        names[0] = "changed";
        Assert.NotNull(captured); captured.Sometimes("missing", "required", _ => true);
        using (var document = JsonDocument.Parse("{\"literal.key\":\"first\"}"))
            Assert.Equal("first", validator.Safe(document.RootElement).All()["literal.key"]);
        Assert.Equal("first", contexts[0].Value.GetString()); Assert.Equal("first", contexts[0].GetValue(@"literal\.key").GetString());
        Assert.Equal(0, validator.Validate(Parse("{\"literal.key\":\"second\"}")).Count);
        Assert.Equal("first", contexts[0].Value.GetString()); Assert.Equal("second", contexts[1].Value.GetString());
    }

    [Fact]
    public void PredicateExceptionsPropagateBeforeRulesAndAfterCallbacks()
    {
        var expected = new InvalidOperationException("predicate failed"); var after = false;
        var validator = new JsonValidator(new Dictionary<string, string> { ["missing"] = "required" }, options =>
        {
            options.Sometimes("other", "required", _ => throw expected);
            options.After.Add(_ => after = true);
        });
        Assert.Same(expected, Assert.Throws<InvalidOperationException>(() => validator.Validate(Parse("{}"))));
        Assert.False(after);
    }

    private static JsonElement Parse(string json) => JsonSerializer.Deserialize<JsonElement>(json);
}
