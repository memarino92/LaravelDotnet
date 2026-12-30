using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// Pinned ValidationValidatorTest inline-message, attribute-name and index/position cases.
public sealed class CustomValidationMessageTests
{
    [Theory]
    [InlineData("name.required")]
    [InlineData("required")]
    [InlineData("name")]
    public void InlineMessagesCanTargetAFieldRuleRuleOrField(string messageKey)
    {
        var validator = Validator("name", "required", options => options.Messages.Add(messageKey, "require it please!"));
        Assert.Equal("require it please!", validator.Validate(Parse("{\"name\":\"\"}")).First());
    }

    [Fact]
    public void FieldRuleOverridesGeneralRuleAndGeneralRuleOverridesFieldOnly()
    {
        var validator = Validator("name", "required", options =>
        {
            options.Messages.Add("name", "field"); options.Messages.Add("required", "rule"); options.Messages.Add("name.required", "field rule");
        });
        Assert.Equal("field rule", validator.Validate(Parse("{}")).First());
        var fallback = Validator("name", "required", options => { options.Messages.Add("name", "field"); options.Messages.Add("required", "rule"); });
        Assert.Equal("rule", fallback.Validate(Parse("{}")).First());
    }

    [Theory]
    [InlineData(true, "wildcard")]
    [InlineData(false, "exact")]
    public void MatchingMessagePatternsUseRegistrationOrderWithinTheSameLookup(bool wildcardFirst, string expected)
    {
        var validator = Validator("names.*", "required", options =>
        {
            if (wildcardFirst) options.Messages.Add("names.*.required", "wildcard");
            options.Messages.Add("names.0.required", "exact");
            if (!wildcardFirst) options.Messages.Add("names.*.required", "wildcard");
        });
        Assert.Equal(expected, validator.Validate(Parse("{\"names\":[\"\"]}")).First());
    }

    [Fact]
    public void WildcardsDoNotCrossPathSegments()
    {
        var validator = Validator("validation.custom.*", "integer", options =>
        {
            options.Messages.Add("validation.custom.*.integer", "should be integer!");
            options.Messages.Add("validation.*.integer", "wrong depth");
        });
        Assert.Equal(new[] { "should be integer!", "should be integer!" }, validator.Validate(Parse("{\"validation\":{\"custom\":[\"string\",\"string\"]}}")).All());
        var deeper = Validator("a.x.y", "required", options => { options.Messages.Add("a.*.required", "wrong depth"); options.Messages.Add("required", "general"); });
        Assert.Equal("general", deeper.Validate(Parse("{}")).First());
    }

    [Theory]
    [InlineData(":attribute is required!", "name is required!")]
    [InlineData(":Attribute is required!", "Name is required!")]
    [InlineData(":ATTRIBUTE is required!", "NAME is required!")]
    public void AttributeCasePlaceholdersAreReplaced(string template, string expected)
        => Assert.Equal(expected, Validator("name", "required", options => options.Messages.Add("required", template)).Validate(Parse("{}")).First());

    [Fact]
    public void ExactLabelsOverrideWildcardLabelsAndApplyToDefaultMessages()
    {
        var validator = Validator("input.*.name", "required", options =>
        {
            options.Attributes.Add("input.*.name", "name"); options.Attributes.Add("input.0.name", "first name");
        });
        var errors = validator.Validate(Parse("{\"input\":[{\"name\":\"\"},{\"name\":\"\"}]}"));
        Assert.Equal("The first name field is required.", errors.First("input.0.name"));
        Assert.Equal("The name field is required.", errors.First("input.1.name"));
    }

    [Theory]
    [InlineData(0, "0", "1", "1st")]
    [InlineData(1, "1", "2", "2nd")]
    [InlineData(2, "2", "3", "3rd")]
    [InlineData(3, "3", "4", "4th")]
    [InlineData(10, "10", "11", "11th")]
    [InlineData(11, "11", "12", "12th")]
    [InlineData(12, "12", "13", "13th")]
    [InlineData(20, "20", "21", "21st")]
    public void IndexPositionAndOrdinalPlaceholdersUseNumericSegments(int index, string zeroBased, string oneBased, string ordinal)
    {
        var validator = Validator("input.*.name", "required", options =>
        {
            options.Messages.Add("input.*.name.required", ":Attribute :INDEX/:position/:ordinal-position/:first-index/:FIRST-POSITION");
            options.Attributes.Add("input.*.name", "name");
        });
        Assert.Equal($"Name {zeroBased}/{oneBased}/{ordinal}/{zeroBased}/{oneBased}", validator.Validate(Parse("{\"input\":{\"" + index + "\":{\"name\":\"\"}}}")).First());
    }

    [Fact]
    public void NestedIndexPlaceholdersAndLabelsCanReferenceSeveralPositions()
    {
        var validator = Validator("rows.*.children.*.name", "required", options =>
        {
            options.Attributes.Add("rows.*.children.*.name", "child :second-position of row :position");
            options.Messages.Add("required", ":Attribute [:index,:second-index,:second-ordinal-position]");
        });
        Assert.Equal("Child 3 of row 2 [1,2,3rd]", validator.Validate(Parse("{\"rows\":{\"1\":{\"children\":{\"2\":{\"name\":\"\"}}}}}")).First());
    }

    [Theory]
    [InlineData("\"bad\"", "integer", "bad")]
    [InlineData("true", "string", "true")]
    [InlineData("null", "string", "empty")]
    [InlineData("[]", "string", ":input")]
    public void InputPlaceholderDisplaysScalarsAndLeavesContainersUntouched(string json, string rule, string expected)
        => Assert.Equal(expected, Validator("value", rule, options => options.Messages.Add(rule, ":input")).Validate(Parse("{\"value\":" + json + "}")).First());

    [Theory]
    [InlineData("size:9", "\"foobarba\"", "size.string", ":attribute should be of length :size", "name should be of length 9")]
    [InlineData("numeric|min:5", "3", "min.numeric", "at least :min", "at least 5")]
    [InlineData("min:2", "[1]", "min.string", "at least :min characters", "at least 2 characters")]
    [InlineData("array|min:2", "[1]", "min.array", "at least :min items", "at least 2 items")]
    [InlineData("list|min:2", "[1]", "min.array", "at least :min items", "at least 2 items")]
    [InlineData("max:2", "\"long\"", "max.string", "at most :max", "at most 2")]
    [InlineData("between:2,4", "\"x\"", "between.string", "from :min to :max", "from 2 to 4")]
    [InlineData("digits:3", "\"12\"", "digits", "need :digits digits", "need 3 digits")]
    [InlineData("digits_between:2,4", "\"1\"", "digits_between", "from :min to :max digits", "from 2 to 4 digits")]
    [InlineData("decimal:2,4", "\"1.0\"", "decimal", "need :decimal decimals", "need 2-4 decimals")]
    [InlineData("multiple_of:3", "4", "multiple_of", "multiple of :value", "multiple of 3")]
    [InlineData("in:red,blue", "\"green\"", "in", "choose :values / :Values / :VALUES", "choose red, blue / Red, Blue / RED, BLUE")]
    [InlineData("starts_with:red,blue", "\"green\"", "starts_with", "start with :values", "start with red, blue")]
    public void RuleSpecificPlaceholdersAndSizeVariantsAreReplaced(string rule, string json, string messageKey, string template, string expected)
        => Assert.Equal(expected, Validator("name", rule, options => options.Messages.Add(messageKey, template)).Validate(Parse("{\"name\":" + json + "}")).First());

    [Fact]
    public void FieldSpecificSizeVariantOverridesGeneralVariant()
    {
        var validator = Validator("name", "size:9", options =>
        { options.Messages.Add("size.string", "general"); options.Messages.Add("name.size.string", "specific :size"); });
        Assert.Equal("specific 9", validator.Validate(Parse("{\"name\":\"short\"}")).First());
    }

    [Fact]
    public void LabelsApplyToOtherFieldsInDefaultAndCustomMessages()
    {
        var validator = Validator("new_value", "same:old_value", options =>
        { options.Attributes.Add("new_value", "new choice"); options.Attributes.Add("old_value", "old choice"); });
        Assert.Equal("The new choice field must match old choice.", validator.Validate(Parse("{\"new_value\":1,\"old_value\":2}")).First());
        var custom = Validator("new_value", "same:old_value", options =>
        { options.Attributes.Add("old_value", "old choice"); options.Messages.Add("same", ":other / :Other / :OTHER"); });
        Assert.Equal("old choice / Old choice / OLD CHOICE", custom.Validate(Parse("{\"new_value\":1,\"old_value\":2}")).First());
    }

    [Theory]
    [InlineData("required_if:kind,person", "person", ":attribute needed when :other is :value", "name needed when type is person")]
    [InlineData("required_unless:kind,red,blue", "green", ":attribute needed unless :other is :values", "name needed unless type is red, blue")]
    [InlineData("required_with:kind,other", "person", "need :attribute with :values", "need name with type / other")]
    public void ConditionalMessagesUseDisplayNamesAndValues(string rule, string kind, string template, string expected)
    {
        var validator = Validator("name", rule, options => { options.Messages.Add("name", template); options.Attributes.Add("kind", "type"); });
        Assert.Equal(expected, validator.Validate(JsonSerializer.SerializeToElement(new { kind })).First());
    }

    [Fact]
    public void ComparisonValuePlaceholderUsesReferencedSize()
    {
        var validator = Validator("count", "numeric|gte:minimum", options => options.Messages.Add("gte.numeric", "at least :value"));
        Assert.Equal("at least 10", validator.Validate(Parse("{\"count\":5,\"minimum\":10}")).First());
        var literal = Validator("count", "numeric|gte:10", options => options.Messages.Add("gte", "at least :value"));
        Assert.Equal("at least 10", literal.Validate(Parse("{\"count\":5}")).First());
    }

    [Fact]
    public void LiteralDotsAndAsterisksAreDistinctFromPatternSyntax()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { [@"literal\.key"] = "required", ["literal.key"] = "required", [@"\*"] = "required" }, options =>
        {
            options.Messages.Add(@"literal\.key.required", "literal"); options.Messages.Add("literal.key.required", "nested");
            options.Messages.Add(@"\*.required", "star");
        });
        var errors = validator.Validate(Parse("{\"literal.key\":\"\",\"literal\":{\"key\":\"\"},\"*\":\"\"}"));
        Assert.Equal(new[] { "literal", "nested" }, errors.Get("literal.key")); Assert.Equal("star", errors.First("*"));
    }

    [Fact]
    public void CustomFailuresUseConfiguredMessagesAndEnumRuleNames()
    {
        var validator = Validator("name", "custom", options =>
        {
            options.CustomRules.Add("custom", new JsonValidationRule(context => context.Fail(":attribute failed")));
            options.Attributes.Add("name", "display name"); options.Messages.Add("name.custom", ":Attribute overridden");
        });
        Assert.Equal("Display name overridden", validator.Validate(Parse("{\"name\":\"x\"}")).First());
        var enums = Validator("name", "state", options =>
        { options.CustomRules.Add("state", JsonValidationRule.Enum<DayOfWeek>()); options.Messages.Add("name.enum", "pick a day"); });
        Assert.Equal("pick a day", enums.Validate(Parse("{\"name\":\"invalid\"}")).First());
    }

    [Fact]
    public void DefaultErrorsDoNotInterpretPlaceholderTextSuppliedAsAValue()
    {
        var validator = Validator("name", "required_if:kind,:attribute", _ => { });
        Assert.Equal("The name field is required when kind is :attribute.", validator.Validate(Parse("{\"kind\":\":attribute\"}")).First());
    }

    [Fact]
    public void MessageAndLabelConfigurationIsSnapshottedAndThrowingPathsUseFormattedErrors()
    {
        JsonValidationOptions? captured = null;
        var validator = Validator("name", "required", options =>
        { captured = options; options.Attributes.Add("name", "Name"); options.Messages.Add("required", ":attribute must be supplied"); });
        Assert.NotNull(captured); captured.Attributes["name"] = "changed"; captured.Messages["required"] = "changed";
        var exception = Assert.Throws<ValidationException>(() => validator.Safe(Parse("{}")));
        Assert.Equal(new[] { "Name must be supplied" }, exception.Errors["name"]);
        Assert.Equal("Name must be supplied", validator.Validate(Parse("{}")).First());
    }

    [Fact]
    public void EmptyTemplatesRemainFailuresAndEmptyAttributeNamesCanBeFormatted()
    {
        var empty = Validator("name", "required", options => options.Messages.Add("required", ""));
        var errors = empty.Validate(Parse("{}"));
        Assert.Equal(1, errors.Count); Assert.Equal("", Assert.Single(errors.ToDictionary()["name"]));
        var emptyName = Validator("", "required", options => options.Messages.Add("required", "[:attribute/:Attribute/:ATTRIBUTE]"));
        Assert.Equal("[//]", emptyName.Validate(Parse("{}")).First());
    }

    [Fact]
    public void ReferenceMembershipUsesConfiguredReferenceLabels()
    {
        var validator = Validator("chosen", "in_array:allowed_codes.*", options => options.Attributes.Add("allowed_codes.*", "available codes"));
        Assert.Equal("The chosen field must exist in available codes.", validator.Validate(Parse("{\"chosen\":3,\"allowed_codes\":[1,2]}")).First());
    }

    private static JsonValidator Validator(string name, string rules, Action<JsonValidationOptions> configure) =>
        new(new Dictionary<string, string> { [name] = rules }, configure);
    private static JsonElement Parse(string json) => JsonSerializer.Deserialize<JsonElement>(json);
}
