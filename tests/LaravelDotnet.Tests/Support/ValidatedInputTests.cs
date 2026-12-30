using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Support;

// Pinned ValidatedInputTest and its TestsInteractsWithDataContract cases.
public sealed class ValidatedInputTests
{
    [Fact]
    public void AccessesSelectsAndEnumeratesInput()
    {
        var input = new ValidatedInput(new Dictionary<string, object?> { ["name"] = "Taylor", ["votes"] = 100 });
        Assert.Equal("Taylor", input.Input("name")); Assert.Equal("Taylor", input["name"]);
        Assert.Equal("Taylor", Assert.Single(input.All("name")).Value);
        Assert.Equal("Taylor", Assert.Single(input.Only("name")).Value);
        Assert.Equal("Taylor", Assert.Single(input.Except("votes")).Value);
        Assert.Equal(new[] { "name", "votes" }, input.Keys());
        Assert.Equal(input.Keys(), input.Select(pair => pair.Key));
        Assert.Equal(2, input.Count); Assert.False(input.IsEmpty);
        Assert.Equal(new object?[] { "Taylor", 100 }, input.All().Values);
        Assert.True(new ValidatedInput().IsEmpty);
    }

    [Fact]
    public void AllIncludesMissingSelectionsWhereOnlyOmitsThem()
    {
        var input = Nested();
        Assert.Null(input.All("missing")["missing"]);
        Assert.Empty(input.Only("missing")); Assert.Empty(input.Only());
        Assert.Equal("Taylor", Arr.Get(input.All("developer.name", "developer.missing"), "developer.name"));
        Assert.True(Arr.Has(input.All("developer.name", "developer.missing"), "developer.missing"));
        Assert.False(Arr.Has(input.Only("developer.name", "developer.missing"), "developer.missing"));
        Assert.Equal("Taylor", Arr.Get(input.Except("name", "developer.age"), "developer.name"));
        Assert.False(Arr.Has(input.Except("name", "developer.age"), "developer.age"));
    }

    [Fact]
    public void MergeReturnsANewContainerAndReplacesRootValues()
    {
        var original = Nested();
        var merged = original.Merge(new Dictionary<string, object?>
        {
            ["votes"] = 100, ["developer"] = new Dictionary<string, object?> { ["new"] = true }
        });
        Assert.Equal(100, merged["votes"]); Assert.Equal("Taylor", merged["name"]);
        Assert.True(merged.Has("developer.new")); Assert.False(merged.Has("developer.name"));
        Assert.True(original.Has("developer.name")); Assert.False(original.Has("votes"));
    }

    [Fact]
    public void MergeRenumbersNumericKeysAndPreservesNumericLookingStrings()
    {
        var input = new ValidatedInput(new Dictionary<string, object?> { ["9"] = "first", ["name"] = "old", ["01"] = "literal" });
        var merged = input.Merge(new Dictionary<string, object?> { ["3"] = "second", ["name"] = "new" });
        Assert.Equal(new[] { "0", "name", "01", "1" }, merged.Keys());
        Assert.Equal(new[] { "first", "new", "literal", "second" }, merged.All().Values);
    }

    [Fact]
    public void NullValuesArePresentUnfilledAndIgnoreLooseScalarDefaults()
    {
        var input = new ValidatedInput(new Dictionary<string, object?> { ["name"] = "Taylor", ["city"] = null });
        Assert.True(input.Exists("city")); Assert.True(input.Has("name", "city")); Assert.True(input.HasAny("city"));
        Assert.False(input.Missing("city")); Assert.False(input.Filled("city")); Assert.True(input.IsNotFilled("city"));
        Assert.False(input.AnyFilled("city")); Assert.True(input.AnyFilled("city", "name"));
        Assert.Equal("", input.String("city", "default")); Assert.False(input.Boolean("city", true));
        Assert.Equal(0, input.Integer("city", 123456)); Assert.Equal(0, input.Float("city", 123.456));
        Assert.Equal(15, input.Clamp("city", 10, 100, 15));
        Assert.True(input.Has()); Assert.False(input.HasAny()); Assert.False(input.Missing());
        object? value = "before";
        Assert.Same(input, input.WhenHas("city", item => { value = item; return null; }));
        Assert.Null(value);
        Assert.Same(input, input.WhenFilled("city", _ => throw new InvalidOperationException()));
        Assert.Same(input, input.WhenMissing("city", _ => throw new InvalidOperationException()));
    }

    [Fact]
    public void NestedNullAndBlankValuesRemainDistinctFromMissing()
    {
        var input = Nested();
        Assert.Equal("fallback", input.Input("developer.missing", "fallback"));
        Assert.True(input.Filled("developer")); Assert.False(input.Filled("developer.age"));
        Assert.True(input.Has("developer.nil")); Assert.Null(input.Input("developer.nil", "fallback"));
        Assert.Null(Arr.Get(input.Only("developer.nil"), "developer.nil"));
        Assert.True(Arr.Has(input.Only("developer.nil"), "developer.nil"));
        Assert.Equal("callback", input.WhenMissing("unknown", _ => "callback"));
        Assert.Equal("default", input.WhenHas("unknown", _ => throw new InvalidOperationException(), () => "default"));
    }

    [Fact]
    public void ReadsWildcardValuesAndSelectors()
    {
        var input = new ValidatedInput(new Dictionary<string, object?>
        {
            ["users"] = new object?[] { new Dictionary<string, object?> { ["name"] = "Taylor" }, new Dictionary<string, object?> { ["name"] = "Jamie" } }
        });
        Assert.Equal(new object?[] { "Taylor", "Jamie" }, Assert.IsType<object?[]>(input.Input("users.*.name")));
        Assert.Equal("Taylor", input.Input("users.{first}.name")); Assert.Equal("Jamie", input.Input("users.{last}.name"));
    }

    [Theory]
    [InlineData("123", "123", "123", 123L, 123.0, false)]
    [InlineData("\"123.456\"", "123.456", "123.456", 123L, 123.456, false)]
    [InlineData("\"001\"", "001", "001", 1L, 1.0, false)]
    [InlineData("true", "1", "fallback", 1L, 1.0, true)]
    [InlineData("false", "", "fallback", 0L, 0.0, false)]
    [InlineData("null", "", "fallback", 0L, 0.0, false)]
    [InlineData("[]", "Array", "fallback", 0L, 0.0, false)]
    [InlineData("\"yes\"", "yes", "yes", 0L, 0.0, true)]
    public void ReadsScalarValuesUsingSharedDataContracts(string json, string text, string strictText, long integer, double number, bool boolean)
    {
        var input = SafeScalar(json);
        Assert.Equal(text, input.String("value")); Assert.Equal(text, input.Str("value"));
        Assert.Equal(strictText, input.String("value", "fallback", strict: true));
        Assert.Equal(integer, input.Integer("value")); Assert.Equal(number, input.Float("value"));
        Assert.Equal(boolean, input.Boolean("value"));
    }

    [Theory]
    [InlineData("\"001\"", null, 1.0)]
    [InlineData("\"12bad\"", null, null)]
    [InlineData("true", null, null)]
    [InlineData("\"12\"", 12L, 12.0)]
    public void StrictNumericReadersRejectInvalidRepresentations(string json, long? integer, double? number)
    {
        var input = SafeScalar(json);
        Assert.Equal(integer, input.Integer("value", null, strict: true));
        Assert.Equal(number, input.Float("value", null, strict: true));
    }

    [Fact]
    public void LazyDefaultsAreOnlyEvaluatedWhenNeeded()
    {
        var input = SafeScalar("\"12\""); var calls = 0;
        Assert.Equal(12, input.IntegerOrElse("value", () => { calls++; return 9; }, strict: true));
        Assert.Equal(9, input.IntegerOrElse("missing", () => { calls++; return 9; }, strict: true));
        Assert.Equal(1, calls);
        Assert.Equal("fallback", input.StringOrElse("missing", () => "fallback"));
        Assert.True(input.BooleanOrElse("missing", () => true)); Assert.Equal(2.5, input.FloatOrElse("missing", () => 2.5));
    }

    [Fact]
    public void ReadsCollectionsArraysAndArrayableValues()
    {
        var input = new ValidatedInput(new Dictionary<string, object?>
        {
            ["users"] = new object?[] { "1", "2", "3" }, ["email"] = "test@example.com", ["wrapped"] = new Collection(new[] { 1, 2 })
        });
        Assert.Equal(new object?[] { "1", "2", "3" }, input.Array("users").Values);
        Assert.Equal("test@example.com", Assert.Single(input.Array("email")).Value);
        Assert.Empty(input.Array("missing")); Assert.Empty(input.Array(["missing"]));
        Assert.Equal(new[] { "users", "email" }, input.Array(["users", "email"]).Keys);
        Assert.Equal(new object?[] { 1, 2 }, input.Array("wrapped").Values);
        Assert.Equal(new object?[] { "1", "2", "3" }, input.Collect("users").All().Values);
        Assert.Equal(3, input.Collect().Count); Assert.True(input.Collect("missing").IsEmpty);
        Assert.Equal(new[] { "users" }, input.Collect(["users"]).All().Keys);
        Assert.Equal(new object?[] { 1, 2 }, new Fluent(new Dictionary<string, object?> { ["users"] = new Collection(new[] { 1, 2 }) }).Array("users").Values);
    }

    private enum Status { [JsonStringEnumMemberName("active")] Active, [JsonStringEnumMemberName("disabled")] Disabled }

    [Fact]
    public void ReadsEnumsAndIdentifiers()
    {
        var input = new ValidatedInput(new Dictionary<string, object?>
        {
            ["status"] = "active", ["statuses"] = new object?[] { "disabled", "invalid", "active" },
            ["uuid"] = "a0a2a2d2-0b87-4a18-83f2-2529882be2de", ["ulid"] = "01ARZ3NDEKTSV4RRFFQ69G5FAV"
        });
        Assert.Equal(Status.Active, input.Enum<Status>("status"));
        Assert.Equal(Status.Disabled, input.Enum<Status>("missing", () => Status.Disabled));
        Assert.Equal(new[] { "0", "2" }, input.Enums<Status>("statuses").Keys);
        Assert.Same(input, input.WhenEnum<Status>("status", _ => null));
        Assert.Equal("active", input.WhenEnum<Status>("status", _ => "active"));
        Assert.Equal(Guid.Parse("a0a2a2d2-0b87-4a18-83f2-2529882be2de"), input.Uuid("uuid"));
        Assert.Equal("01ARZ3NDEKTSV4RRFFQ69G5FAV", input.Ulid("ulid")!.ToString());
        Assert.Null(input.Uuid("missing")); Assert.Null(input.Ulid("missing"));
        Assert.Throws<FormatException>(() => input.Uuid("status"));
    }

    [Fact]
    public void FileReturnsOnlyAnActualUploadedFile()
    {
        var file = new FormFile(Stream.Null, 0, 0, "avatar", "document.pdf");
        var input = new ValidatedInput(new Dictionary<string, object?> { ["name"] = "Taylor", ["avatar"] = file });
        Assert.Same(file, input.File("avatar")); Assert.Null(input.File("name")); Assert.Null(input.File("missing"));
        Assert.Equal("default", input.File("missing", "default")); Assert.Equal("default", input.File("name", "default"));
    }

    [Fact]
    public void IndexerWritesLiteralRootKeysAndAppendRetainsItsNumericHistory()
    {
        var input = Nested(); input["developer.name"] = "literal";
        Assert.Equal("Taylor", input["developer.name"]); // Reading uses data_get; writing sets a literal root key.
        Assert.Equal("literal", input.All()["developer.name"]);
        Assert.True(input.Remove("developer.name")); Assert.Equal("Taylor", input["developer.name"]);
        input["9"] = "nine"; Assert.True(input.Remove("9")); input[null] = "ten";
        Assert.Equal("ten", input["10"]);
        Assert.Same(input, input.Append("eleven")); Assert.Equal("eleven", input["11"]);
        input[long.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture)] = "max";
        Assert.Throws<OverflowException>(() => input.Append("overflow"));
    }

    [Fact]
    public void ExposedContainersAreIndependentCopies()
    {
        var original = new Dictionary<string, object?> { ["nested"] = new Dictionary<string, object?> { ["value"] = 1 } };
        var input = new ValidatedInput(original);
        Assert.IsType<Dictionary<string, object?>>(original["nested"])["value"] = 2;
        Assert.Equal(1, input.Input("nested.value"));
        Assert.IsType<Dictionary<string, object?>>(input.All()["nested"])["value"] = 3;
        Assert.IsType<Dictionary<string, object?>>(input["nested"])["value"] = 4;
        Assert.IsType<Dictionary<string, object?>>(Assert.Single(input).Value)["value"] = 5;
        Assert.Equal(1, input.Input("nested.value"));
        Assert.Equal("{\"nested\":{\"value\":1}}", input.ToJson());
    }

    [Fact]
    public void SafeValidatesOnceSelectsFieldsAndAppliesExclusions()
    {
        var callbacks = 0;
        var validator = new JsonValidator(new Dictionary<string, string>
        {
            ["name"] = "required|string", ["secret"] = "exclude", ["profile"] = "array", ["profile.age"] = "integer"
        }, options => options.After.Add(_ => callbacks++));
        ValidatedInput input;
        using (var document = JsonDocument.Parse("{\"name\":\"Taylor\",\"secret\":1,\"other\":2,\"profile\":{\"age\":27,\"extra\":true}}"))
            input = validator.Safe(document.RootElement, excludeUnvalidatedArrayKeys: true);
        Assert.Equal(1, callbacks); Assert.Equal("Taylor", input.String("name"));
        Assert.False(input.Has("secret")); Assert.False(input.Has("other")); Assert.False(input.Has("profile.extra"));
        Assert.Equal(27, input.Integer("profile.age"));
        var selected = validator.Safe(JsonSerializer.Deserialize<JsonElement>("{\"name\":\"Taylor\"}"), ["name", "missing"]);
        Assert.Equal("Taylor", Assert.Single(selected).Value); Assert.Equal(2, callbacks);
        Assert.Throws<ValidationException>(() => validator.Safe(JsonSerializer.Deserialize<JsonElement>("{}")));
    }

    private static ValidatedInput Nested() => new(new Dictionary<string, object?>
    {
        ["name"] = "Taylor", ["developer"] = new Dictionary<string, object?> { ["name"] = "Taylor", ["age"] = "", ["nil"] = null }
    });

    private static ValidatedInput SafeScalar(string json)
    {
        using var document = JsonDocument.Parse("{\"value\":" + json + "}");
        return new JsonValidator(new Dictionary<string, string> { ["value"] = "" }).Safe(document.RootElement);
    }
}
