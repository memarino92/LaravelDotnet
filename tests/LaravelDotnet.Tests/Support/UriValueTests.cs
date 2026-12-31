using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Html;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class UriValueTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "uri-values.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    internal static object? Decode(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number => value.TryGetInt64(out var integer) ? (object)integer : value.GetDouble(),
        JsonValueKind.Object when value.GetProperty("type").GetString() == "array" => value.GetProperty("entries").EnumerateArray().ToDictionary(entry => entry.GetProperty("key").GetString()!, entry => Decode(entry.GetProperty("value")), StringComparer.Ordinal),
        JsonValueKind.Object when value.GetProperty("type").GetString() == "enum" => System.Enum.Parse(UriQueryStringTests.ReferenceEnumType(value.GetProperty("class").GetString()!), value.GetProperty("name").GetString()!),
        JsonValueKind.Object when value.GetProperty("type").GetString() == "date" => DateTimeOffset.Parse(value.GetProperty("value").GetString()!, CultureInfo.InvariantCulture),
        JsonValueKind.Object when value.GetProperty("type").GetString() == "interval" => new CalendarInterval(value.GetProperty("years").GetInt64(), value.GetProperty("months").GetInt64(), value.GetProperty("days").GetInt64(), value.GetProperty("hours").GetInt64(), value.GetProperty("minutes").GetInt64(), value.GetProperty("seconds").GetInt64(), value.GetProperty("microseconds").GetInt64(), value.GetProperty("invert").GetInt32() != 0),
        _ => DecodeBytes(Convert.FromBase64String(value.GetProperty("raw").GetString()!)),
    };
    private static object DecodeBytes(byte[] value) { try { return new UTF8Encoding(false, true).GetString(value); } catch (DecoderFallbackException) { return value; } }
    internal static object? Invoke(UriValue uri, string method, object?[] arguments) => method switch
    {
        "query" => uri.Query(),
        "withQuery" => uri.WithQuery((Dictionary<string, object?>)arguments[0]!, arguments.Length < 2 || (bool)arguments[1]!),
        "replaceQuery" => uri.ReplaceQuery((Dictionary<string, object?>)arguments[0]!),
        "withQueryIfMissing" => uri.WithQueryIfMissing((Dictionary<string, object?>)arguments[0]!),
        "withoutQuery" => uri.WithoutQuery(arguments[0] is string key ? [key] : ((Dictionary<string, object?>)arguments[0]!).Values.Cast<string>().ToArray()),
        "pushOntoQuery" => uri.PushOntoQuery((string)arguments[0]!, arguments[1]),
        "authority" => uri.Authority(),
        "scheme" => uri.Scheme(),
        "user" => uri.User(arguments.Length > 0 && (bool)arguments[0]!),
        "password" => uri.Password(),
        "host" => uri.Host(),
        "port" => uri.Port(),
        "origin" => uri.Origin(),
        "path" => uri.Path(),
        "pathSegments" => uri.PathSegments(),
        "fragment" => uri.Fragment(),
        "value" or "toString" or "__toString" => uri.Value(),
        "toHtml" => uri.ToHtml(),
        "toStringable" => uri.ToStringable(),
        "decode" => uri.DecodeUtf8(),
        "isEmpty" => uri.IsEmpty(),
        "isNotEmpty" => uri.IsNotEmpty(),
        "jsonSerialize" => uri.JsonSerialize(),
        "userWithPassword" => uri.User(true),
        "rawPath" => uri.RawPath,
        "rawQuery" => uri.RawQuery,
        "withoutFragment" => uri.WithoutFragment(),
        "withFragment" => uri.WithFragment((string)arguments[0]!),
        "withScheme" => uri.WithScheme((string)arguments[0]!),
        "withHost" => uri.WithHost((string)arguments[0]!),
        "withPort" => uri.WithPort(arguments[0] is null ? null : Convert.ToInt64(arguments[0], CultureInfo.InvariantCulture)),
        "withPath" => arguments[0] is byte[] path ? uri.WithPath(path.AsSpan()) : uri.WithPath((string)arguments[0]!),
        "withUser" => uri.WithUser((string?)arguments[0], arguments.Length > 1 ? (string?)arguments[1] : null),
        _ => throw new InvalidOperationException("Unknown URI reference operation: " + method),
    };
    internal static void Compare(JsonElement expected, object? actual, string context)
    {
        if (expected.ValueKind == JsonValueKind.Null) { Assert.True(actual is null, context + ": expected null, actual " + actual); return; }
        if (expected.ValueKind is JsonValueKind.True or JsonValueKind.False) { Assert.Equal(expected.GetBoolean(), actual); return; }
        if (expected.ValueKind == JsonValueKind.Number) { Assert.Equal(expected.GetDouble(), Convert.ToDouble(actual, CultureInfo.InvariantCulture)); return; }
        var type = expected.GetProperty("type").GetString();
        if (type == "interval")
        {
            var interval = Assert.IsType<CalendarInterval>(actual);
            var components = new Dictionary<string, long> { ["years"] = interval.Years, ["months"] = interval.Months, ["days"] = interval.Days, ["hours"] = interval.Hours, ["minutes"] = interval.Minutes, ["seconds"] = interval.Seconds, ["microseconds"] = interval.Microseconds, ["invert"] = interval.Invert ? 1 : 0 };
            foreach (var field in components) Assert.Equal(expected.GetProperty(field.Key).GetInt64(), field.Value);
            return;
        }
        if (type == "date")
        {
            var date = Assert.IsType<DateTimeOffset>(actual);
            Assert.Equal(expected.GetProperty("value").GetString(), date.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffffzzz", CultureInfo.InvariantCulture)); return;
        }
        if (type is "uuid" or "ulid")
        {
            Assert.True(type == "uuid" ? actual is Guid : actual is Ulid);
            Assert.Equal(expected.GetProperty("value").GetString(), actual!.ToString()); return;
        }
        if (type == "enum")
        {
            Assert.Equal(UriQueryStringTests.ReferenceEnumType(expected.GetProperty("class").GetString()!), actual!.GetType());
            Assert.Equal(expected.GetProperty("name").GetString(), actual.ToString()); return;
        }
        if (type == "uri-query") { Compare(JsonSerializer.SerializeToElement(new { type = "bytes", raw = expected.GetProperty("raw").GetString() }), Assert.IsType<UriQueryString>(actual).Value(), context); return; }
        if (type == "uri") { Snapshot(expected.GetProperty("snapshot"), Assert.IsAssignableFrom<UriValue>(actual)); return; }
        if (type is "bytes" or "stringable")
        {
            if (type == "stringable") Assert.IsType<Stringable>(actual);
            var raw = actual switch { byte[] bytes => bytes, Stringable text => text.ToBytes(), string text => Encoding.UTF8.GetBytes(text), _ => throw new InvalidOperationException("Expected URI string result: " + context) };
            Assert.True(Convert.FromBase64String(expected.GetProperty("raw").GetString()!).AsSpan().SequenceEqual(raw), context + ": expected " + expected.GetProperty("raw").GetString() + ", actual " + Convert.ToBase64String(raw)); return;
        }
        var entries = expected.GetProperty("entries").EnumerateArray().ToArray();
        var values = Arr.IterableEntries(Assert.IsAssignableFrom<IEnumerable>(actual)).ToArray(); Assert.Equal(entries.Length, values.Length);
        for (var index = 0; index < entries.Length; index++) { Assert.Equal(entries[index].GetProperty("key").GetString(), values[index].Key); Compare(entries[index].GetProperty("value"), values[index].Value, context); }
    }
    private static void Snapshot(JsonElement snapshot, UriValue actual)
    {
        foreach (var field in snapshot.EnumerateObject()) Compare(field.Value, Invoke(actual, field.Name, []), field.Name + " of " + actual.Value());
    }
    [Theory]
    [MemberData(nameof(Cases))]
    public void ValuesMatchPinnedLaravel(string source, string json)
    {
        Assert.NotEmpty(source); using var fixture = JsonDocument.Parse(json); var instances = new Dictionary<int, UriValue>();
        foreach (var step in fixture.RootElement.GetProperty("events").EnumerateArray())
        {
            var id = step.GetProperty("id").GetInt32();
            if (step.GetProperty("op").GetString() == "new")
            {
                var input = Convert.FromBase64String(step.GetProperty("input").GetString()!);
                if (step.TryGetProperty("error", out _)) { var error = Record.Exception(() => new UriValue(input.AsSpan())); Assert.True(error is UriFormatException, "Expected URI error for " + Convert.ToBase64String(input) + "; actual " + error); continue; }
                UriValue value;
                try { value = new UriValue(input.AsSpan()); }
                catch (UriFormatException error) { throw new InvalidOperationException("Unexpected URI error for " + Convert.ToBase64String(input), error); }
                instances[id] = value; Snapshot(step.GetProperty("snapshot"), value); continue;
            }
            var method = step.GetProperty("method").GetString()!; var arguments = step.GetProperty("arguments").EnumerateArray().Select(Decode).ToArray();
            if (step.TryGetProperty("error", out _)) { Assert.Throws<UriFormatException>(() => Invoke(instances[id], method, arguments)); continue; }
            var result = Invoke(instances[id], method, arguments);
            var expected = step.GetProperty("result"); Compare(expected, result, source);
            if (expected.ValueKind == JsonValueKind.Object && expected.GetProperty("type").GetString() == "uri") instances[expected.GetProperty("id").GetInt32()] = Assert.IsAssignableFrom<UriValue>(result);
        }
    }
    [Fact]
    public void ComponentChangesPreserveTheOriginalAndTheSubclassFactory()
    {
        var original = new DerivedUriValue("https://user:pass@example.com:8080/a?x=1#f");
        var changed = Assert.IsType<DerivedUriValue>(original.WithUser(null, "pass").WithPath("//new/path").WithoutFragment());
        Assert.Null(changed.User()); Assert.Equal(":pass", changed.User(true));
        Assert.Equal("https://:pass@example.com:8080/new/path?x=1", changed.Value());
        Assert.Null(new UriValue(changed).User()); Assert.Null(UriValue.Of(changed).User());
        Assert.Equal("https://user:pass@example.com:8080/a?x=1#f", original.Value()); Assert.NotSame(original, changed);
    }
    [Fact]
    public void JsonAndHtmlUseTheUriString()
    {
        var value = new UriValue("https://example.com/a?x=1&y=2");
        var json = JsonSerializer.Serialize(value); Assert.Equal(value.Value(), JsonSerializer.Deserialize<UriValue>(json)!.Value());
        var options = new JsonSerializerOptions(); options.Converters.Add(new UriValueJsonConverter());
        using var derived = JsonDocument.Parse(JsonSerializer.Serialize(new DerivedUriValue(value.Value()), options));
        Assert.Equal(value.Value(), derived.RootElement.GetString());
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<UriValue>("123"));
        using var writer = new StringWriter(); ((IHtmlContent)value).WriteTo(writer, HtmlEncoder.Default);
        Assert.Equal(value.Value(), writer.ToString()); Assert.Equal(value.Value(), value.ToHtml());
    }
    [Fact]
    public void FluentConversionAndRawQueryDecodingPreserveBytes()
    {
        var bytes = Encoding.ASCII.GetBytes("https://example.com/").Concat(new byte[] { 0xff }).ToArray();
        var text = new Stringable(bytes.AsSpan()); var uri = text.ToUri();
        Assert.Equal("https://example.com/%FF", uri.Value()); Assert.Equal(bytes, text.ToBytes());
        var query = new UriValue("https://example.com/?x=%FF");
        Assert.Equal(Encoding.ASCII.GetBytes("https://example.com/?x=").Concat(new byte[] { 0xff }).ToArray(), query.DecodeUtf8());
        Assert.Throws<DecoderFallbackException>(() => query.Decode());
        Assert.Throws<EncoderFallbackException>(() => new UriValue("\ud800"));
        Assert.Throws<EncoderFallbackException>(() => uri.WithFragment("\ud800"));
        Assert.Equal("https://example.com/%FE", uri.WithPath(new byte[] { 0xfe }.AsSpan()).Value());
    }
    private sealed class DerivedUriValue : UriValue
    {
        internal DerivedUriValue(string value) : base(value) { }
        private DerivedUriValue(UriValue value) : base(value) { }
        protected override UriValue New(UriValue value) => new DerivedUriValue(value);
    }
}
