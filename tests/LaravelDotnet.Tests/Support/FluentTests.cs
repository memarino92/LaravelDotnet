using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class FluentTests
{
    [Fact]
    public void CollectReadsAllAttributesNestedValuesOrSelectedPaths()
    {
        var data = new Fluent().Set("users", new[] { "1", "2", "3" }).Set("roles", new[] { "4", "5", "6" })
            .Set("email", "test@example.com");
        Assert.Equal(new[] { "users", "roles", "email" }, data.Collect().All().Keys);
        Assert.Equal(new object?[] { "1", "2", "3" }, data.Collect("users").All().Values);
        Assert.Equal("test@example.com", Assert.Single(data.Collect("email")).Value);
        Assert.True(data.Collect("missing").IsEmpty);
        Assert.True(data.Collect(["missing"]).IsEmpty);
        Assert.Equal(new[] { "4", "5", "6" }, Assert.IsType<object?[]>(Assert.Single(data.Collect(["roles"])).Value));
        Assert.Equal(new[] { "users", "email" }, data.Collect(["users", "email"]).All().Keys);
        Assert.True(new Fluent().Collect().IsEmpty);
        var products = new[] { "forge", "vapor", "spark" };
        Assert.Equal(products, new Fluent(products).Collect().All().Values);
        Assert.Equal(products, data.Set("authors.taylor.products", products).Collect("authors.taylor.products").All().Values);
    }

    [Theory]
    [InlineData("123", 123, 123L)]
    [InlineData(456, 456, 456L)]
    [InlineData("0", 0, 0L)]
    [InlineData("-5", -5, -5L)]
    [InlineData("+5", 5, 5L)]
    [InlineData(" 901 ", 901, 901L)]
    [InlineData("123.45", 123, null)]
    [InlineData("1.0", 1, null)]
    [InlineData("078", 78, null)]
    [InlineData("1ab", 1, null)]
    [InlineData("2_000", 2, null)]
    [InlineData("1e3", 1000, null)]
    [InlineData("nan", 0, null)]
    [InlineData("", 0, null)]
    public void IntegerReadsNumericAttributes(object value, long expected, long? strict)
    {
        var data = new Fluent().Set("nested.number", value);
        Assert.Equal(expected, data.Integer("nested.number"));
        Assert.Equal(strict, data.Integer("nested.number", null, strict: true));
    }

    [Theory]
    [InlineData("1.23", 1.23, 1.23)]
    [InlineData(45.6, 45.6, 45.6)]
    [InlineData("123", 123, 123d)]
    [InlineData(5, 5, 5d)]
    [InlineData("0", 0, 0d)]
    [InlineData("-1.5", -1.5, -1.5)]
    [InlineData(".6", .6, .6)]
    [InlineData("0.78", .78, .78)]
    [InlineData(" 90.1 ", 90.1, 90.1)]
    [InlineData("1e3", 1000, 1000d)]
    [InlineData("1.ab", 1, null)]
    [InlineData("1,000", 1, null)]
    [InlineData("nan", 0, null)]
    [InlineData("INF", 0, null)]
    [InlineData("", 0, null)]
    public void FloatReadsNumericAttributes(object value, double expected, double? strict)
    {
        var data = new Fluent().Set("nested.number", value);
        Assert.Equal(expected, data.Float("nested.number"));
        Assert.Equal(strict, data.Float("nested.number", null, strict: true));
    }

    [Fact]
    public void NumericAccessorsUseFallbacksForMissingAndInvalidStrictValues()
    {
        var data = new Fluent().Set("list", new[] { "1" }).Set("zero", "0").Set("flag", true);
        Assert.Equal(123456, data.Integer("missing", 123456));
        Assert.Equal(123.456, data.Float("missing", 123.456));
        foreach (var path in new[] { "list", "flag", "missing" })
        {
            Assert.Null(data.Integer(path, null, strict: true));
            Assert.Null(data.Float(path, null, strict: true));
            Assert.Equal(7, data.IntegerOrElse(path, () => 7, strict: true));
            Assert.Equal(7.5, data.FloatOrElse(path, () => 7.5, strict: true));
        }
        Assert.Equal(0, data.IntegerOrElse("zero", () => throw new InvalidOperationException(), strict: true));
        Assert.Equal(0, data.FloatOrElse("zero", () => throw new InvalidOperationException(), strict: true));
    }

    [Theory]
    [InlineData(123, "123")]
    [InlineData("456", "456")]
    [InlineData(123.456, "123.456")]
    [InlineData("123.456", "123.456")]
    [InlineData("0.000", "0.000")]
    [InlineData("abc", "abc")]
    [InlineData("", "")]
    public void StringAndStrPreserveTextAndFormatNumbers(object value, string expected)
    {
        var data = new Fluent().Set("field.value", value);
        Assert.Equal(expected, data.String("field.value"));
        Assert.Equal(expected, data.Str("field.value", "default", strict: true));
        Assert.Equal(expected, data.StringOrElse("field.value", () => throw new InvalidOperationException(), strict: true));
    }

    [Fact]
    public void StringUsesFallbacksForMissingAndStrictlyUnsupportedValues()
    {
        var data = new Fluent().Set("list", new[] { "a", "b" }).Set("flag", true);
        Assert.Equal("", data.Str("missing"));
        Assert.Equal("default", data.Str("missing", "default"));
        Assert.Equal("1", data.String("flag"));
        foreach (var path in new[] { "list", "flag", "missing" })
        {
            Assert.Equal("", data.String(path, strict: true));
            Assert.Equal("default", data.StringOrElse(path, () => "default", strict: true));
        }
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData("1", true)]
    [InlineData("0", false)]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("on", true)]
    [InlineData("off", false)]
    [InlineData("yes", true)]
    [InlineData("no", false)]
    public void ReadsRecognizedBooleanAttributes(object value, bool expected)
    {
        var data = new Fluent().Set("user.active", value);
        Assert.Equal(expected, data.Boolean("user.active"));
        Assert.Equal(expected, data.BooleanOrElse("user.active", () => throw new InvalidOperationException(), strict: true));
    }

    [Fact]
    public void BooleanUsesTheStrictFallbackForEmptyAndUnrecognizedAttributes()
    {
        var data = new Fluent().Set("two", "2").Set("maybe", "maybe").Set("empty", "")
            .Set("blank", "   ").Set("list", new[] { "1" });
        foreach (var path in new[] { "two", "maybe", "empty", "blank", "list", "missing" })
        {
            Assert.False(data.Boolean(path));
            Assert.Null(data.Boolean(path, null, strict: true));
            Assert.True(data.BooleanOrElse(path, () => true, strict: true));
        }
        Assert.True(data.Boolean("missing", true));
        Assert.False(data.Boolean("maybe", true));
    }

    [Fact]
    public void ReadsArraysFromAllAttributesSelectedPathsOrOneField()
    {
        var data = new Fluent().Set("users", new[] { "1", "2", "3" }).Set("roles", new[] { "4", "5", "6" })
            .Set("email", "test@example.com");
        Assert.Equal(new object?[] { "1", "2", "3" }, data.Array("users").Values);
        Assert.Equal("test@example.com", Assert.Single(data.Array("email")).Value);
        Assert.Empty(data.Array("missing"));
        Assert.Empty(data.Array(["missing"]));
        Assert.Equal(new[] { "4", "5", "6" }, Assert.IsType<object?[]>(Assert.Single(data.Array(["roles"])).Value));
        Assert.Equal(new[] { "users", "email" }, data.Array(["users", "email"]).Keys);
        Assert.Equal(new[] { "users", "roles", "email" }, data.Array().Keys);
        Assert.Empty(new Fluent().Array());
        data.Set("nested", new Fluent().Set("0", 1).Set("1", 2));
        Assert.Equal(new object?[] { 1, 2 }, data.Array("nested").Values);
    }

    [Fact]
    public void ClampsNumericAttributesAndBoundsTheFallbackForOtherValues()
    {
        var data = new Fluent().Set("page.size", 100).Set("float", 9.24).Set("numeric_string", "50")
            .Set("empty", "").Set("string", "string").Set("prefix", "12px").Set("bool", true);
        Assert.Equal(100, data.Clamp("page.size", 100, 101));
        Assert.Equal(10, data.Clamp("page.size", -10, 10));
        Assert.Equal(25, data.Clamp("missing", 25, 100, 1));
        Assert.Equal(100, data.Clamp("page.size", 1, 250, 99));
        Assert.Equal(22.4, data.Clamp("page.size", 1.11, 22.4, 2));
        Assert.Equal(9.24, data.Clamp("float", 1, 10));
        Assert.Equal(50, data.Clamp("numeric_string", 1, 100));
        foreach (var key in new[] { "empty", "string", "prefix", "bool" })
            Assert.Equal(15, data.Clamp(key, 10, 100, 15));
    }

    [Fact]
    public void ReadsUuidAndUlidAttributes()
    {
        const string uuid = "a0a2a2d2-0b87-4a18-83f2-2529882be2de";
        const string ulid = "01ARZ3NDEKTSV4RRFFQ69G5FAV";
        var data = new Fluent().Set("user.uuid", uuid).Set("upper", uuid.ToUpperInvariant())
            .Set("user.ulid", ulid).Set("lower", ulid.ToLowerInvariant()).Set("empty", "").Set("invalid", "invalid");
        Assert.Null(data.Uuid("empty"));
        Assert.Null(data.Uuid("missing"));
        Assert.Equal(Guid.Parse(uuid), data.Uuid("user.uuid"));
        Assert.Equal(data.Uuid("user.uuid"), data.Uuid("upper"));
        Assert.Throws<FormatException>(() => data.Uuid("invalid"));
        Assert.Null(data.Ulid("empty"));
        Assert.Null(data.Ulid("missing"));
        Assert.Equal(ulid, data.Ulid("user.ulid")?.ToString());
        Assert.Equal(data.Ulid("user.ulid"), data.Ulid("lower"));
        Assert.Throws<FormatException>(() => data.Ulid("invalid"));
        Assert.Throws<FormatException>(() => data.Ulid("user.uuid"));
    }

    private enum Status { [System.Text.Json.Serialization.JsonStringEnumMemberName("pending")] Pending, Active }

    [Fact]
    public void ReadsNestedEnumsAndPreservesKeysOfValidValues()
    {
        var data = new Fluent().Set("user.status", "pending").Set("zero", 0)
            .Set("values", new[] { "pending", "invalid", "Active" }).Set("empty", "");
        Assert.Equal(Status.Pending, data.Enum<Status>("user.status", () => throw new InvalidOperationException()));
        Assert.Equal(DayOfWeek.Sunday, data.Enum<DayOfWeek>("zero"));
        Assert.Null(data.Enum<Status>("missing"));
        Assert.Equal(Status.Active, data.Enum<Status>("empty", () => Status.Active));
        Assert.Equal(new Dictionary<string, Status> { ["0"] = Status.Pending, ["2"] = Status.Active }, data.Enums<Status>("values"));
        Assert.Equal(Status.Pending, data.Enums<Status>("user.status")["0"]);
        Assert.Empty(data.Enums<Status>("missing"));
        Assert.Equal("Pending", data.WhenEnum<Status>("user.status", status => status.ToString()));
        Assert.Same(data, data.WhenEnum<Status>("user.status", _ => false));
        Assert.Same(data, data.WhenEnum<Status>("missing", _ => throw new InvalidOperationException()));
        Assert.Equal("fallback", data.WhenEnum<Status>("empty", _ => "wrong", () => "fallback"));
    }

    [Fact]
    public void OnlyRebuildsSelectedPathsAndExceptRemovesPathsFromACopy()
    {
        var fluent = new Fluent(new Dictionary<string, object?> { ["name"] = "Taylor", ["age"] = "",
            ["developer"] = new Dictionary<string, object?> { ["name"] = "Taylor", ["age"] = "", ["city"] = null } });
        Assert.Equal(new[] { "name", "age" }, fluent.Only("name", "age", "missing").Keys);
        Assert.Empty(fluent.Only("developer.skills"));
        var selected = fluent.Only("developer.name", "developer.city", "developer.skills");
        var nested = Assert.IsType<Dictionary<string, object?>>(selected["developer"]);
        Assert.Equal(new[] { "name", "city" }, nested.Keys);
        Assert.Equal("Taylor", nested["name"]);
        Assert.Null(nested["city"]);
        var rest = fluent.Except("developer.name", "age", "missing");
        Assert.Equal(new[] { "name", "developer" }, rest.Keys);
        Assert.Equal(new[] { "age", "city" }, Assert.IsType<Dictionary<string, object?>>(rest["developer"]).Keys);
        Assert.True(fluent.Has("developer.name", "age"));
    }

    [Fact]
    public void SetWritesNestedAttributesAndExpandsWildcardSegments()
    {
        var fluent = new Fluent();
        Assert.Same(fluent, fluent.Set("name", "Taylor").Set("developer", true).Set("posts", 25));
        fluent.Set("computer.color", "silver");
        Assert.Equal("Taylor", fluent["name"]);
        Assert.Equal(true, fluent["developer"]);
        Assert.Equal(25, fluent["posts"]);
        Assert.Equal("silver", fluent.Get("computer.color"));
        fluent.Set("users.0.name", "Taylor").Set("users.1.name", "Abigail").Set("users.*.active", true);
        Assert.Equal(new object?[] { true, true }, Assert.IsType<object?[]>(fluent.Get("users.*.active")));
        Assert.Equal("Abigail", fluent.Get("users.1.name"));
    }

    [Fact]
    public void ConditionalCallbacksReceiveTheNestedValueAndReturnTheSelectedResult()
    {
        var data = new Fluent(new Dictionary<string, object?> { ["user"] = new Dictionary<string, object?>
            { ["name"] = "Taylor", ["blank"] = "", ["nil"] = null } });
        Assert.Equal("Taylor", data.WhenHas("user.name", value => value));
        Assert.Equal("Taylor", data.WhenFilled("user.name", value => value));
        Assert.Equal("absent", data.WhenMissing("user.email", value => value ?? "absent"));
        Assert.Same(data, data.WhenHas("user.nil", value => { Assert.Null(value); return "0"; }));
        Assert.Same(data, data.WhenFilled("user.blank", _ => throw new InvalidOperationException()));
        Assert.Same(data, data.WhenMissing("user.nil", _ => throw new InvalidOperationException()));
        Assert.Equal("fallback", data.WhenHas("user.email", _ => "wrong", () => "fallback"));
        Assert.Null(data.WhenFilled("user.blank", _ => "wrong", () => null));
        Assert.Equal(false, data.WhenMissing("user.name", _ => "wrong", () => false));
    }

    [Fact]
    public void PresenceChecksCountNullAndBlankValuesAndTraverseNestedAttributes()
    {
        var data = new Fluent(new Dictionary<string, object?> { ["name"] = "Taylor", ["city"] = null,
            ["foo"] = new Dictionary<string, object?> { ["bar"] = "bar", ["baz"] = "" } });
        Assert.True(data.Has("name", "city", "foo.baz"));
        Assert.True(data.Exists("foo.bar"));
        Assert.False(data.Has("foo.bar", "foo.bax"));
        Assert.True(data.Missing("name", "email"));
        Assert.False(data.Missing("city"));
        Assert.True(data.HasAny("email", "foo.baz"));
        Assert.False(data.HasAny("email", "foo.bax"));
    }

    [Fact]
    public void FilledChecksAcceptZeroFalseAndArraysAndRejectBlankOrMissingFields()
    {
        var data = new Fluent(new { name = "Taylor", age = "", city = "   ", zero = "0", flag = false,
            foo = new Dictionary<string, object?> { ["bar"] = "hello", ["baz"] = "" } });
        Assert.True(data.Filled("name", "zero", "flag", "foo", "foo.bar"));
        Assert.False(data.Filled("name", "email"));
        Assert.True(data.IsNotFilled("age", "city", "foo.baz", "missing"));
        Assert.False(data.IsNotFilled("name", "missing"));
        Assert.True(data.AnyFilled("age", "foo.bar"));
        Assert.False(data.AnyFilled("foo.baz", "missing"));
    }

    [Fact]
    public void ConstructorReadsPublicObjectAttributesAndIndexedSequences()
    {
        var fluent = new Fluent(new { name = "Taylor", age = 25 });
        Assert.Equal(new Dictionary<string, object?> { ["name"] = "Taylor", ["age"] = 25 }, fluent.ToDictionary());
        Assert.Equal(new object?[] { "foo" }, new Fluent(new[] { "foo" }).ToDictionary().Values);
        Assert.Equal("foo", new Fluent(new List<string> { "foo" }.Where(_ => true))["0"]);
        Assert.Equal(25, new Fluent(new Dictionary<string, int> { ["age"] = 25 })["age"]);
    }

    [Fact]
    public void JsonPreservesPhpListAndMapShapes()
    {
        var fluent = new Fluent();
        Assert.Equal("[]", fluent.ToJson());
        fluent["0"] = "foo";
        Assert.Equal("""["foo"]""", fluent.ToJson());
        fluent["2"] = new Dictionary<string, object?> { ["0"] = "nested" };
        Assert.Equal("""{"0":"foo","2":["nested"]}""", fluent.ToJson());
    }

    [Fact]
    public void PrettyJsonUsesFourSpacesAndKeepsInsertionOrder()
    {
        var fluent = new Fluent(new Dictionary<string, object?> { ["foo"] = "bar", ["bar"] = "foo" });
        var expected = fluent.ToJson(new System.Text.Json.JsonSerializerOptions { WriteIndented = true, IndentSize = 4 });
        Assert.Equal(expected, fluent.ToPrettyJson());
        Assert.Contains("\n    \"foo\"", expected);
    }

    [Fact]
    public void NestedLookupAndScopeReadScalarsListsAndFallbacks()
    {
        var fluent = new Fluent(new Dictionary<string, object?>
        {
            ["user"] = new Dictionary<string, object?> { ["name"] = "taylor", ["age"] = null },
            ["user.name"] = "literal",
            ["authors"] = new Dictionary<string, object?> { ["taylor"] = new { products = new[] { "forge", "vapour", "spark" } } }
        });
        Assert.Equal("literal", fluent["user.name"]);
        Assert.Equal("taylor", fluent.Get("user.name"));
        Assert.Null(fluent.Get("user.age", "fallback"));
        Assert.Equal("taylor", fluent.Scope("user.name")["0"]);
        Assert.Equal("dayle", fluent.Scope("user.missing", "dayle")["0"]);
        Assert.Equal(new[] { "forge", "vapour", "spark" }, fluent.Scope("authors.taylor.products").ToDictionary().Values);
        Assert.Equal(new[] { "foo", "bar" }, fluent.Scope("missing", new[] { "foo", "bar" }).ToDictionary().Values);
        Assert.True(fluent.Scope("missing").IsEmpty);
    }

    [Fact]
    public void ConstructorFillAndIterationRetainLiteralAttributes()
    {
        static IEnumerable<KeyValuePair<string, object?>> Initial()
        {
            yield return new("name", "Taylor");
            yield return new("age", 25);
        }
        var fluent = new Fluent(Initial());
        Assert.Equal("Taylor", fluent["name"]);
        Assert.Equal("Default", fluent.Value("foo", "Default"));
        Assert.Null(fluent["foo"]);
        Assert.Same(fluent, fluent.Fill(new Dictionary<string, object?> { ["email"] = "john.doe@example.com", ["age"] = 30 }));
        Assert.Equal(new[] { "name", "age", "email" }, fluent.Select(pair => pair.Key));
        Assert.Equal(30, fluent.ToDictionary()["age"]);
        fluent["user.name"] = null;
        Assert.Null(fluent.Value("user.name", "Default"));
        Assert.True(fluent.Remove("user.name"));
        Assert.Equal("Default", fluent.Value("user.name", "Default"));
    }

    [Fact]
    public void EmptyStateAndExportedAttributesReflectIndependentSnapshots()
    {
        var fluent = new Fluent();
        Assert.True(fluent.IsEmpty);
        fluent["items"] = new[] { "first" };
        Assert.False(fluent.IsEmpty);
        Assert.IsType<object?[]>(fluent.ToDictionary()["items"])[0] = "changed";
        Assert.Equal("first", Assert.IsType<object?[]>(fluent["items"])[0]);
        Assert.True(fluent.Remove("items"));
        Assert.True(fluent.IsEmpty);
    }
}
