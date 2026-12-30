using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class ExclusionValidationTests
{
    // ValidationValidatorTest::testExclude, testExcludeUnless, testExcludeValuesAreReallyRemoved,
    // testExcludedAttributesDoNotExcludeAttributesSharingTheirName, testExcludeWithValuesAreReallyRemoved.
    [Theory]
    [InlineData("{\"has_appointment\":false,\"appointment_date\":\"should be excluded\"}", "{\"has_appointment\":\"required|bool\",\"appointment_date\":\"exclude\"}", "{\"has_appointment\":false}")]
    [InlineData("{\"cat\":\"Felix\",\"mouse\":\"Jerry\"}", "{\"cat\":\"required|string\",\"mouse\":\"exclude_unless:cat,Tom|required|string\"}", "{\"cat\":\"Felix\"}")]
    [InlineData("{\"cat\":\"Felix\"}", "{\"cat\":\"required|string\",\"mouse\":\"exclude_unless:cat,Tom|required|string\"}", "{\"cat\":\"Felix\"}")]
    [InlineData("{\"cat\":\"Tom\",\"mouse\":\"Jerry\"}", "{\"cat\":\"required|string\",\"mouse\":\"exclude_unless:cat,Tom|required|string\"}", "{\"cat\":\"Tom\",\"mouse\":\"Jerry\"}")]
    [InlineData("{\"foo\":true,\"bar\":\"baz\"}", "{\"foo\":\"nullable\",\"bar\":\"exclude_unless:foo,null\"}", "{\"foo\":true}")]
    [InlineData("{\"bar\":\"Hello\"}", "{\"bar\":\"exclude_unless:foo,true\"}", "{}")]
    [InlineData("{\"bar\":\"Hello\"}", "{\"bar\":\"exclude_unless:foo,null\"}", "{\"bar\":\"Hello\"}")]
    [InlineData("{\"cat\":\"Tom\",\"mouse\":\"Jerry\"}", "{\"cat\":\"required|string\",\"mouse\":\"exclude_if:cat,Tom|required|string\"}", "{\"cat\":\"Tom\"}")]
    [InlineData("{\"price\":{\"amount\":10},\"price_note\":\"On sale\"}", "{\"price\":\"exclude|array\",\"price.amount\":\"integer\",\"price_note\":\"string\"}", "{\"price_note\":\"On sale\"}")]
    [InlineData("{\"cat\":\"Tom\",\"mouse\":\"Jerry\"}", "{\"cat\":\"string\",\"mouse\":\"string|exclude_with:cat\"}", "{\"cat\":\"Tom\"}")]
    [InlineData("{\"bar\":\"Hello\"}", "{\"bar\":\"exclude_if:foo,null\"}", "{\"bar\":\"Hello\"}")]
    [InlineData("{\"foo\":null,\"bar\":null}", "{\"bar\":\"exclude_if:foo,null|required\"}", "{}")]
    [InlineData("{\"foo\":false,\"bar\":0}", "{\"bar\":\"exclude_if:foo,false|string\"}", "{}")]
    [InlineData("{\"foo\":\"0\",\"bar\":0}", "{\"foo\":\"boolean\",\"bar\":\"exclude_if:foo,false|string\"}", "{\"foo\":\"0\"}")]
    [InlineData("{\"foo\":null,\"bar\":0}", "{\"bar\":\"exclude_with:foo|string\"}", "{}")]
    [InlineData("{\"foo\":\"\",\"bar\":0}", "{\"bar\":\"exclude_without:foo|string\"}", "{}")]
    [InlineData("{\"foo\":0,\"bar\":\"keep\"}", "{\"bar\":\"exclude_without:foo|string\"}", "{\"bar\":\"keep\"}")]
    [InlineData("{\"foo\":false,\"bar\":\"keep\"}", "{\"bar\":\"exclude_without:foo|string\"}", "{\"bar\":\"keep\"}")]
    [InlineData("{\"bar\":0}", "{\"bar\":\"exclude_without:foo|string\"}", "{}")]
    [InlineData("{\"foo\":1,\"bar\":0}", "{\"bar\":\"exclude_without:foo,missing|string\"}", "{}")]
    [InlineData("{\"foo\":1,\"bar\":0}", "{\"bar\":\"exclude_with:missing,foo|integer\"}", "{\"bar\":0}")]
    [InlineData("{}", "{\"bar\":\"sometimes|exclude|required\"}", "{}")]
    [InlineData("{\"parent\":{\"child\":\"keep\",\"secret\":\"remove\"}}", "{\"parent\":\"array\",\"parent.secret\":\"exclude\"}", "{\"parent\":{\"child\":\"keep\"}}")]
    [InlineData("{\"items\":[\"first\",\"remove\",\"third\"]}", "{\"items\":\"array\",\"items.1\":\"exclude\"}", "{\"items\":{\"0\":\"first\",\"2\":\"third\"}}")]
    [InlineData("{\"items\":[{\"secret\":1},{\"secret\":2}]}", "{\"items\":\"array\",\"items.*.secret\":\"exclude\"}", "{\"items\":[{},{}]}")]
    [InlineData("{\"literal.key\":{\"secret\":1},\"literal\":{\"key\":\"keep\"}}", "{\"literal\\\\.key\":\"exclude\",\"literal.key\":\"string\"}", "{\"literal\":{\"key\":\"keep\"}}")]
    [InlineData("{\"*\":\"remove\",\"other\":\"keep\"}", "{\"\\\\*\":\"exclude\",\"other\":\"string\"}", "{\"other\":\"keep\"}")]
    public void ExcludesOnlyMatchingFields(string input, string rules, string expected)
    {
        var validator = Validator(rules); var data = Parse(input);
        Assert.Equal(0, validator.Validate(data).Count);
        AssertData(expected, validator.Validated(data));
        Assert.Equal(input, data.GetRawText());
    }

    // providesPassingExcludeIfData nested-05 and nested-06.
    [Theory]
    [InlineData("{\"type\":\"boat\",\"wheels\":\"should be excluded\"}")]
    [InlineData("{\"type\":\"boat\"}")]
    public void WildcardsResolveCorrespondingRow(string boat)
    {
        var validator = Validator("""
            {"vehicles.*.type":"required|in:car,boat","vehicles.*.wheels":"exclude_if:vehicles.*.type,boat|required|numeric"}
            """);
        AssertData("""{"vehicles":[{"type":"car","wheels":4},{"type":"boat"}]}""",
            validator.Validated(Parse("{\"vehicles\":[{\"type\":\"car\",\"wheels\":4}," + boat + "]}")));
    }

    // providesPassingExcludeIfData nested-07, retaining the unruled junk through the wheels parent.
    [Fact]
    public void NestedExclusionsRemoveValuesInsideRetainedParents()
    {
        var validator = Validator("""
            {"vehicles.*.type":"required|in:car,boat","vehicles.*.wheels":"exclude_if:vehicles.*.type,boat|required|array",
            "vehicles.*.wheels.*.color":"required|in:red,blue","vehicles.*.wheels.*.shape":"exclude_unless:vehicles.*.wheels.*.color,red|required|in:square,round"}
            """);
        var input = Parse("""
            {"vehicles":[{"type":"car","wheels":[{"color":"red","shape":"square"},{"color":"blue","shape":"hexagon"},{"color":"red","shape":"round","junk":"no rule, still present"},{"color":"blue","shape":"triangle"}]},{"type":"boat"}]}
            """);
        AssertData("""
            {"vehicles":[{"type":"car","wheels":[{"color":"red","shape":"square"},{"color":"blue"},{"color":"red","shape":"round","junk":"no rule, still present"},{"color":"blue"}]},{"type":"boat"}]}
            """, validator.Validated(input));
    }

    [Theory]
    [InlineData("denied", false)]
    [InlineData("profile", true)]
    public void ExcludedReferencesRemainVisibleUntilRemovalAtTheEnd(string type, bool fails)
    {
        // ValidationValidatorTest::testExcludeBeforeADependentRule.
        var validator = Validator("""{"type":"required|string|exclude","profile_id":"nullable|required_if:type,profile|integer"}""");
        var input = JsonSerializer.SerializeToElement(new { profile_id = (object?)null, type });
        Assert.Equal(fails, validator.Validate(input).Has("profile_id"));
        if (!fails) AssertData("{\"profile_id\":null}", validator.Validated(input));
    }

    [Fact]
    public void ParentExclusionRunsBeforeWildcardChildrenRegardlessOfDeclarationOrder()
    {
        var validator = Validator("""
            {"rows.*.name":"required|string","rows":"exclude_if:enabled,false|required|array","enabled":"boolean"}
            """);
        AssertData("{\"enabled\":false}", validator.Validated(Parse("{\"enabled\":false,\"rows\":[{\"name\":42}]}")));
    }

    [Fact]
    public void NonexcludedWildcardRowsStillReportTheirErrors()
    {
        // providesFailingExcludeIfData: only the car's missing wheels are required.
        var validator = Validator("""
            {"vehicles.*.price":"required|numeric","vehicles.*.type":"required|in:car,boat","vehicles.*.wheels":"exclude_if:vehicles.*.type,boat|required|numeric"}
            """);
        var errors = validator.Validate(Parse("""{"vehicles":[{"price":100,"type":"car"},{"price":500,"type":"boat"}]}"""));
        Assert.Equal(new[] { "vehicles.0.wheels" }, errors.Keys);
        Assert.Equal("The vehicles.0.wheels field is required.", errors.First());
    }

    [Fact]
    public void ExclusionStateDoesNotLeakBetweenInputs()
    {
        var validator = Validator("""{"enabled":"boolean","value":"exclude_if:enabled,false|required|integer"}""");
        var excluded = Parse("{\"enabled\":false,\"value\":\"invalid\"}");
        AssertData("{\"enabled\":false}", validator.Validated(excluded));
        Assert.True(validator.Validate(Parse("{\"enabled\":true,\"value\":\"invalid\"}")).Has("value"));
        AssertData("{\"enabled\":false}", validator.Validated(excluded));
    }

    [Fact]
    public void ExcludeWithoutKeepsRequiredErrorsFromEarlierRules()
    {
        // ValidationValidatorTest::testExcludeWithout.
        var validator = Validator("""
            {"country":"exclude_without:region|nullable|required_with:region|string|min:3","region":"exclude_without:country|nullable|required_with:country|string|min:3"}
            """);
        var errors = validator.Validate(Parse("{\"region\":\"South\"}"));
        Assert.Equal(new[] { "country" }, errors.Keys);
        Assert.Equal("The country field is required when region is present.", errors.First());
    }

    [Theory]
    [InlineData("string|exclude", true)]
    [InlineData("exclude|string", false)]
    [InlineData("bail|string|exclude", true)]
    public void RuleOrderingAndBailArePreserved(string rule, bool fails)
        => Assert.Equal(fails, new JsonValidator(new Dictionary<string, string> { ["value"] = rule })
            .Validate(Parse("{\"value\":1}")).Has("value"));

    [Theory]
    [InlineData("exclude_if")]
    [InlineData("exclude_if:field")]
    [InlineData("exclude_unless:field")]
    [InlineData("exclude_with")]
    [InlineData("exclude_without")]
    public void ReferencesRequireParameters(string rule)
        => Assert.Throws<ArgumentException>(() => new JsonValidator(new Dictionary<string, string> { ["value"] = rule }));

    private static JsonValidator Validator(string rules) => new(JsonSerializer.Deserialize<Dictionary<string, string>>(rules)!);
    private static JsonElement Parse(string json) => JsonSerializer.Deserialize<JsonElement>(json);
    private static JsonNode? Normalize(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => new JsonObject(value.EnumerateObject().Select(p => KeyValuePair.Create(p.Name, Normalize(p.Value)))),
        JsonValueKind.Array => new JsonObject(value.EnumerateArray().Select((v, i) => KeyValuePair.Create(i.ToString(System.Globalization.CultureInfo.InvariantCulture), Normalize(v)))),
        _ => JsonNode.Parse(value.GetRawText())
    };
    private static void AssertData(string expected, object actual)
    {
        var serialized = JsonSerializer.SerializeToElement(actual);
        Assert.True(JsonNode.DeepEquals(Normalize(Parse(expected)), Normalize(serialized)),
            $"Expected {expected}; actual {serialized.GetRawText()}");
    }
}
