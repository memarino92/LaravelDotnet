using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class ValidatedDataTests
{
    // ValidationValidatorTest::testValidatedDoesntThrowOnPass and testValidateReturnsValidatedData*.
    [Theory]
    [InlineData("{}", "{}", "{}")]
    [InlineData("{\"foo\":\"bar\",\"extra\":true}", "{\"foo\":\"required\"}", "{\"foo\":\"bar\"}")]
    [InlineData("{\"foo\":\"bar\",\"baz\":\"qux\"}", "{\"foo\":\"required\",\"baz\":\"required\"}", "{\"foo\":\"bar\",\"baz\":\"qux\"}")]
    [InlineData("{\"nested\":{\"foo\":\"bar\",\"baz\":\"\"},\"array\":[1,2]}", "{\"nested.foo\":\"required\",\"array.*\":\"integer\"}", "{\"nested\":{\"foo\":\"bar\"},\"array\":[1,2]}")]
    [InlineData("{\"nested\":[{\"bar\":\"baz\",\"extra\":true},{\"bar\":\"baz2\",\"extra\":true}]}", "{\"nested.*.bar\":\"required\"}", "{\"nested\":[{\"bar\":\"baz\"},{\"bar\":\"baz2\"}]}")]
    // testSometimesAllowsMissingAndValidNestedValues: retain 0 and 2, do not renumber.
    [InlineData("{\"items\":[{\"quantity\":\"__missing__\"},{},{\"quantity\":null}]}", "{\"items.*.quantity\":\"sometimes|nullable|in:__missing__\"}", "{\"items\":{\"0\":{\"quantity\":\"__missing__\"},\"2\":{\"quantity\":null}}}")]
    [InlineData("{\"literal.key\":\"yes\",\"literal\":{\"key\":\"no\"}}", "{\"literal\\\\.key\":\"string\"}", "{\"literal.key\":\"yes\"}")]
    [InlineData("{\"x\":{\"*\":\"yes\",\"other\":\"no\"}}", "{\"x.\\\\*\":\"string\"}", "{\"x\":{\"*\":\"yes\"}}")]
    [InlineData("{\"blank\":\"\",\"nil\":null}", "{\"blank\":\"string\",\"nil\":\"nullable|string\",\"missing\":\"sometimes|string\"}", "{\"blank\":\"\",\"nil\":null}")]
    [InlineData("[\"a\",\"b\",\"c\"]", "{\"1\":\"string\"}", "{\"1\":\"b\"}")]
    public void ReturnsOnlyRuleAddressedValues(string input, string rules, string expected)
        => AssertData(expected, Validator(rules).Validated(Parse(input)));

    // ValidationValidatorTest::testExcludingArrays and testArrayNullableWithUnvalidatedArrayKeys.
    [Theory]
    [InlineData(false, "{\"users\":[{\"name\":\"Mohamed\",\"location\":\"cairo\"}]}", "{\"users\":\"array\",\"users.*.name\":\"string\"}", "{\"users\":[{\"name\":\"Mohamed\",\"location\":\"cairo\"}]}")]
    [InlineData(true, "{\"users\":[{\"name\":\"Mohamed\",\"location\":\"cairo\"}]}", "{\"users\":\"array\",\"users.*.name\":\"string\"}", "{\"users\":[{\"name\":\"Mohamed\"}]}")]
    [InlineData(true, "{\"admin\":{\"name\":\"Mohamed\",\"location\":\"cairo\"},\"users\":[{\"name\":\"Mohamed\",\"location\":\"cairo\"}]}", "{\"admin\":\"array\",\"admin.name\":\"string\",\"users\":\"array\",\"users.*.name\":\"string\"}", "{\"admin\":{\"name\":\"Mohamed\"},\"users\":[{\"name\":\"Mohamed\"}]}")]
    [InlineData(true, "{\"users\":[{\"name\":\"Mohamed\",\"location\":\"cairo\"}]}", "{\"users\":\"array\"}", "{\"users\":[{\"name\":\"Mohamed\",\"location\":\"cairo\"}]}")]
    [InlineData(true, "{\"users\":[\"mohamed\",\"zain\"]}", "{\"users\":\"array\",\"users.*\":\"string\"}", "{\"users\":[\"mohamed\",\"zain\"]}")]
    [InlineData(true, "{\"users\":{\"admins\":[{\"name\":\"mohamed\",\"job\":\"dev\"}],\"unvalidated\":\"foobar\"}}", "{\"users\":\"array\",\"users.admins\":\"array\",\"users.admins.*.name\":\"string\"}", "{\"users\":{\"admins\":[{\"name\":\"mohamed\"}]}}")]
    [InlineData(true, "{\"users\":[1,2,3]}", "{\"users\":\"array|max:10\"}", "{\"users\":[1,2,3]}")]
    [InlineData(true, "{\"users\":[{\"name\":\"Mohamed\",\"location\":\"cairo\"}]}", "{\"users\":\"list\",\"users.*.name\":\"string\"}", "{\"users\":[{\"name\":\"Mohamed\"}]}")]
    [InlineData(true, "{\"x\":null}", "{\"x\":\"array|nullable\",\"x.key\":\"string\"}", "{\"x\":null}")]
    [InlineData(true, "{\"profile\":{\"name\":\"first\",\"email\":\"a@b.test\"}}", "{\"profile\":\"array:name,email\",\"profile.name\":\"string\"}", "{\"profile\":{\"name\":\"first\",\"email\":\"a@b.test\"}}")]
    [InlineData(true, "{\"x.y\":{\"name\":\"first\",\"extra\":true},\"x\":{\"y\":\"keep\"}}", "{\"x\\\\.y\":\"array\",\"x\\\\.y.name\":\"string\",\"x.y\":\"string\"}", "{\"x.y\":{\"name\":\"first\"},\"x\":{\"y\":\"keep\"}}")]
    public void CanExcludeUnvalidatedArrayChildren(bool exclude, string input, string rules, string expected)
        => AssertData(expected, Validator(rules).Validated(Parse(input), exclude));

    [Theory]
    [InlineData("{}", "{\"foo\":\"required\"}", "foo")]
    [InlineData("{\"profile\":{\"age\":\"__missing__\"}}", "{\"profile.age\":\"sometimes|integer\"}", "profile.age")]
    [InlineData("{\"items\":[{\"quantity\":\"__missing__\"}]}", "{\"items.*.quantity\":\"sometimes|integer\"}", "items.0.quantity")]
    public void InvalidDataThrowsEvenAfterSeparateValidation(string input, string rules, string key)
    {
        var validator = Validator(rules); var data = Parse(input);
        Assert.True(validator.Validate(data).Has(key));
        var exception = Assert.Throws<ValidationException>(() => validator.Validated(data));
        Assert.True(exception.Errors.ContainsKey(key));
    }

    [Fact]
    public void ResultsOwnTheirDataAndDoNotLeakAcrossCalls()
    {
        var validator = Validator("{\"profile\":\"array\",\"profile.name\":\"string\"}");
        Dictionary<string, object?> first;
        using (var document = JsonDocument.Parse("{\"profile\":{\"name\":\"first\",\"extra\":[1,2]}}"))
            first = validator.Validated(document.RootElement);
        Assert.Equal("first", Arr.Get(first, "profile.name"));
        var second = validator.Validated(Parse("{\"profile\":{\"name\":\"second\"}}"));
        Assert.Equal("second", Arr.Get(second, "profile.name"));
        Assert.Equal("first", Arr.Get(first, "profile.name"));
        Assert.False(Arr.Has(second, "profile.extra"));
    }

    private static JsonValidator Validator(string rules) => new(JsonSerializer.Deserialize<Dictionary<string, string>>(rules)!);
    private static JsonElement Parse(string json) => JsonSerializer.Deserialize<JsonElement>(json);

    // PHP arrays can be lists or sparse maps; normalize container keys for structural comparison.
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
