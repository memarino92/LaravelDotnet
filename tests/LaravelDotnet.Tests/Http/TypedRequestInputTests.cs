using System.Text;
using System.Text.Json;
using LaravelDotnet.Http;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Http;

public class TypedRequestInputTests
{
    [Fact]
    public async Task CollectReadsCombinedInputAndSelectedNestedFields()
    {
        var request = new DefaultHttpContext().Request;
        request.ContentType = "application/json";
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes("""{"authors":{"taylor":{"products":["forge","vapor","spark"]}}}"""));
        request.QueryString = new("?email=test");
        var input = await request.ReadLaravelInputAsync();
        Assert.Equal(new object?[] { "forge", "vapor", "spark" }, input.Collect("authors.taylor.products").All().Values);
        Assert.Equal("test", Assert.Single(input.Collect("email")).Value);
        Assert.Equal("authors", Assert.Single(input.Collect(["authors.taylor"])).Key);
        Assert.Equal(2, input.Collect().Count);
        Assert.Empty(input.Collect(["missing"]));
    }

    [Fact]
    public async Task ReadsRequestFieldsAsIndependentFluentAttributes()
    {
        var request = new DefaultHttpContext().Request;
        request.ContentType = "application/json";
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes("""{"user":{"name":"Michael","role":"admin"},"users":null}"""));
        var input = await request.ReadLaravelInputAsync();
        var user = input.Fluent("user");
        Assert.Equal(new[] { "Michael", "admin" }, user.ToDictionary().Values);
        Assert.True(input.Fluent("users").IsEmpty);
        Assert.True(input.Fluent("not_found").IsEmpty);
        Assert.Equal("guest", input.Fluent("users", new Dictionary<string, object?> { ["role"] = "guest" })["role"]);
        Assert.Equal("Michael", input.Fluent().Get("user.name"));
        Assert.Equal("admin", input.Fluent(["user.role"]).Get("user.role"));
        user["name"] = "changed";
        Assert.Equal("Michael", input.Input("user.name"));
    }

    [Theory]
    [InlineData("?name=Taylor&age=", false, "name,age")]
    [InlineData("", true, "foo")]
    [InlineData("?name=Taylor", true, "name,foo")]
    [InlineData("?foo=input", true, "foo,foo")]
    public async Task ListsInputKeysThenFileKeys(string query, bool hasFiles, string expected)
    {
        var request = new DefaultHttpContext().Request;
        request.Method = "GET";
        request.QueryString = new(query);
        if (hasFiles)
        {
            request.ContentType = "multipart/form-data; boundary=form";
            var files = new FormFileCollection
            {
                new FormFile(Stream.Null, 0, 0, "foo[0]", "one.jpg"),
                new FormFile(Stream.Null, 0, 0, "foo[1]", "two.jpg")
            };
            request.Form = new FormCollection(new(), files);
        }
        var input = await request.ReadLaravelInputAsync();
        Assert.Equal(expected.Split(','), input.Keys());
    }

    [Fact]
    public async Task ReadsArraysAndSelectsNamedInputs()
    {
        var request = new DefaultHttpContext().Request;
        request.ContentType = "application/json";
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes("""
            {"users":["1","2","3"],"roles":["4","5","6"],"email":"test@example.com"}
            """));
        var input = await request.ReadLaravelInputAsync();
        Assert.Equal(new object?[] { "1", "2", "3" }, input.Array("users").Values);
        Assert.Equal("test@example.com", input.Array("email")["0"]);
        Assert.Empty(input.Array("missing"));
        Assert.Empty(input.Array(["missing"]));
        Assert.Equal(new object?[] { "4", "5", "6" }, Assert.IsType<object?[]>(input.Array(["roles"])["roles"]));
        Assert.Equal(new[] { "users", "email" }, input.Array(["users", "email"]).Keys);
        Assert.Equal(new[] { "users", "roles", "email" }, input.Array().Keys);
        var empty = await new DefaultHttpContext().Request.ReadLaravelInputAsync();
        Assert.Empty(empty.Array());
    }

    [Theory]
    [InlineData("123", "123", "123")]
    [InlineData("\"456\"", "456", "456")]
    [InlineData("123.456", "123.456", "123.456")]
    [InlineData("\"123.456\"", "123.456", "123.456")]
    [InlineData("\"0.000\"", "0.000", "0.000")]
    [InlineData("\"abc\"", "abc", "abc")]
    [InlineData("\"\"", "", "")]
    [InlineData("true", "1", "default")]
    [InlineData("null", "", "default")]
    [InlineData("[]", "Array", "default")]
    public async Task ReadsStringValues(string raw, string expected, string strict)
    {
        var request = new DefaultHttpContext().Request;
        request.ContentType = "application/json";
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes("{\"field\":" + raw + "}"));
        var input = await request.ReadLaravelInputAsync();
        Assert.Equal(expected, input.String("field"));
        Assert.Equal(expected, input.Str("field"));
        Assert.Equal(strict, input.String("field", "default", strict: true));
        Assert.Equal("", input.String("missing"));
        Assert.Equal("default", input.Str("missing", "default"));
    }

    [Fact]
    public async Task RunsOnlyTheSelectedInputCallback()
    {
        var request = new DefaultHttpContext().Request;
        request.QueryString = new("?name=Taylor&empty=&user[name]=Taylor");
        var input = await request.ReadLaravelInputAsync();
        Assert.Equal("callback-Taylor", input.WhenHas("name", value => $"callback-{value}"));
        Assert.Equal("callback-Taylor", input.WhenFilled("user.name", value => $"callback-{value}"));
        Assert.Same(input, input.WhenHas("name", _ => null));
        Assert.Same(input, input.WhenFilled("name", _ => false));
        Assert.Same(input, input.WhenMissing("missing", value => value));
        Assert.Equal("callback", input.WhenMissing("missing", _ => "callback"));
        Assert.Same(input, input.WhenHas("missing", _ => throw new InvalidOperationException()));
        Assert.Same(input, input.WhenFilled("empty", _ => throw new InvalidOperationException()));
        Assert.Same(input, input.WhenMissing("name", _ => throw new InvalidOperationException()));
        Assert.Equal("default", input.WhenHas("missing", _ => "wrong", () => "default"));
        Assert.Equal("default", input.WhenFilled("empty", _ => "wrong", () => "default"));
        Assert.Null(input.WhenMissing("empty", _ => "wrong", () => null));
        Assert.Same(input, input.WhenHas("empty", _ => "0"));
    }

    [Fact]
    public async Task ReadsUuidValuesFromInput()
    {
        const string uuid = "a0a2a2d2-0b87-4a18-83f2-2529882be2de";
        var request = new DefaultHttpContext().Request;
        request.QueryString = new($"?empty=&uuid={uuid}&upper={uuid.ToUpperInvariant()}&invalid=invalid");
        var input = await request.ReadLaravelInputAsync();
        Assert.Null(input.Uuid("empty"));
        Assert.Null(input.Uuid("missing"));
        Assert.Equal(Guid.Parse(uuid), input.Uuid("uuid"));
        Assert.Equal(input.Uuid("uuid"), input.Uuid("upper"));
        Assert.Throws<FormatException>(() => input.Uuid("invalid"));
    }

    [Fact]
    public async Task ReadsUlidValuesFromInput()
    {
        const string canonical = "01ARZ3NDEKTSV4RRFFQ69G5FAV";
        var request = new DefaultHttpContext().Request;
        request.QueryString = new($"?empty=&ulid={canonical}&lower={canonical.ToLowerInvariant()}&invalid=invalid&uuid=a0a2a2d2-0b87-4a18-83f2-2529882be2de");
        var input = await request.ReadLaravelInputAsync();
        Assert.Null(input.Ulid("empty"));
        Assert.Null(input.Ulid("missing"));
        var ulid = Assert.IsType<LaravelDotnet.Support.Ulid>(input.Ulid("ulid"));
        Assert.Equal(canonical, ulid.ToString());
        Assert.Equal(ulid, input.Ulid("lower"));
        Assert.Throws<FormatException>(() => input.Ulid("invalid"));
        Assert.Throws<FormatException>(() => input.Ulid("uuid"));
    }

    public static IEnumerable<object?[]> Cases()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "typed-request-input.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        foreach (var row in document.RootElement.EnumerateArray())
            yield return [row.GetProperty("json").GetString(), row.GetProperty("boolean").GetBoolean(),
                row.GetProperty("booleanStrict").Deserialize<bool?>(), row.GetProperty("integer").GetInt64(),
                row.GetProperty("integerStrict").Deserialize<long?>(), row.GetProperty("float").GetDouble(),
                row.GetProperty("floatStrict").Deserialize<double?>()];
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task ReadsLaravelScalarValues(string json, bool boolean, bool? strictBoolean,
        long integer, long? strictInteger, double number, double? strictNumber)
    {
        var request = new DefaultHttpContext().Request;
        request.ContentType = "application/json";
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var input = await request.ReadLaravelInputAsync();
        Assert.Equal(boolean, input.Boolean("field"));
        Assert.Equal(strictBoolean, input.Boolean("field", null, strict: true));
        Assert.Equal(integer, input.Integer("field"));
        Assert.Equal(strictInteger, input.Integer("field", null, strict: true));
        Assert.Equal(number, input.Float("field"));
        Assert.Equal(strictNumber, input.Float("field", null, strict: true));
    }

    [Fact]
    public async Task UsesExplicitDefaultsForMissingAndInvalidQueryFields()
    {
        var request = new DefaultHttpContext().Request;
        request.QueryString = new("?bad=maybe&zero=0");
        var input = await request.ReadLaravelInputAsync();
        Assert.True(input.Boolean("missing", true));
        Assert.False(input.Boolean("zero", true, strict: true));
        Assert.True(input.Boolean("bad", true, strict: true));
        Assert.Equal(7L, input.Integer("bad", 7, strict: true));
        Assert.Equal(7.5, input.Float("bad", 7.5, strict: true));
        Assert.Equal(0L, input.Integer("zero", 7, strict: true));
    }
}
