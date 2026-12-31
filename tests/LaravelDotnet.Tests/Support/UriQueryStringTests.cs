using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Support;
using LaravelDotnet.Routing;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class UriQueryStringTests
{
    [Fact]
    public void GenericEnumsPreserveZeroMembersAndEvaluateFallbacksLazily()
    {
        var query = new UriValue("/?value=A&values[one]=A&values[two]=invalid&zero=0&bad=word").Query();
        Assert.Equal(TestStringBackedEnum.A, query.Enum<TestStringBackedEnum>("value", () => throw new InvalidOperationException()));
        Assert.Equal(TestIntegerBackedEnum.zero, query.Enum<TestIntegerBackedEnum>("zero"));
        Assert.Equal(new Dictionary<string, TestStringBackedEnum> { ["one"] = TestStringBackedEnum.A }, query.Enums<TestStringBackedEnum>("values"));
        var calls = 0;
        Assert.Equal(TestStringBackedEnum.B, query.Enum<TestStringBackedEnum>("missing", () => { calls++; return TestStringBackedEnum.B; }));
        Assert.Equal(1, calls);
        Assert.Equal("zero", query.WhenEnum<TestIntegerBackedEnum>("zero", value => value.ToString()));
        Assert.Same(query, query.WhenEnum<TestIntegerBackedEnum>("zero", _ => false));
        Assert.Throws<ArgumentException>(() => query.Enum<TestIntegerBackedEnum>("bad"));
        Assert.Equal("unsupported", query.Enum("value", typeof(object), "unsupported"));
        Assert.Empty(query.Enums("values", typeof(object)));
    }
    [Fact]
    public void UpdatesPreserveRawKeysModelsAndTheSubclassFactory()
    {
        var original = new DerivedUri("https://example.com/?%FF=%80&a=one#fragment");
        var updates = new PhpValueArray { [new byte[] { 0xfe }] = new byte[] { 0xfd }, ["model"] = new RouteModel() };
        var changed = Assert.IsType<DerivedUri>(original.WithQuery(updates));
        Assert.Equal("https://example.com/?%FF=%80&a=one&%FE=%FD&model=route%2Fkey#fragment", changed.Value());
        Assert.Equal("https://example.com/?%FF=%80&a=one#fragment", original.Value());
        Assert.Equal(new byte[] { 0xfd }, changed.Query().ToArrayUtf8()[new byte[] { 0xfe }]);
        Assert.Throws<DecoderFallbackException>(() => changed.Query().ToArray());
        Assert.Equal("https://example.com/#fragment", changed.ReplaceQuery(new PhpValueArray()).Value());
    }
    [Fact]
    public void ParsedArraysAndBinaryStringsAreIndependentSnapshots()
    {
        var query = new UriValue("/?a=%FF&nested[x]=one").Query();
        var first = query.ToArrayUtf8(); ((byte[])first["a"]!)[0] = 0;
        ((PhpValueArray)first["nested"]!)["x"] = "changed";
        Assert.Equal(new byte[] { 0xff }, query.GetUtf8("a"));
        Assert.Equal("one", query.Get("nested.x"));
        var selected = query.Except("nested"); ((byte[])selected["a"]!)[0] = 0;
        Assert.Equal(new byte[] { 0xff }, query.Get("a"));
        var source = new Dictionary<string, object?>(); source["cycle"] = source;
        Assert.Throws<ArgumentException>(() => new UriValue().WithQuery(source));
    }
    private sealed class RouteModel : IUrlRoutable { public object GetRouteKey(string? bindingField = null) => "route/key"; }
    private sealed class DerivedUri : UriValue
    {
        internal DerivedUri(string value) : base(value) { }
        private DerivedUri(UriValue value) : base(value) { }
        protected override UriValue New(UriValue value) => new DerivedUri(value);
    }
    public static IEnumerable<object[]> Interactions()
    {
        foreach (var name in new[] { "uri-query-interactions", "uri-query-identifiers", "interval-values" })
        {
            using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name + ".json")));
            foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
        }
    }
    [Theory]
    [MemberData(nameof(Interactions))]
    public void InteractionsMatchPinnedLaravel(string source, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var instances = new Dictionary<int, object>();
        foreach (var step in fixture.RootElement.GetProperty("events").EnumerateArray())
        {
            var id = step.GetProperty("id").GetInt32();
            if (step.GetProperty("op").GetString() == "new")
            {
                var uri = new UriValue(Convert.FromBase64String(step.GetProperty("input").GetString()!).AsSpan());
                instances[id] = uri;
                foreach (var field in step.GetProperty("snapshot").EnumerateObject()) UriValueTests.Compare(field.Value, UriValueTests.Invoke(uri, field.Name, []), source);
                continue;
            }
            var method = step.GetProperty("method").GetString()!;
            var arguments = step.GetProperty("arguments").EnumerateArray().Select(argument => argument.ValueKind == JsonValueKind.Object && argument.GetProperty("type").GetString() == "callback" ? new CallbackProbe(argument) : UriValueTests.Decode(argument)).ToArray();
            var receiver = instances[id];
            if (step.TryGetProperty("error", out var error))
            {
                if (method == "interval")
                {
                    if (error.GetString() == "ValueError") Assert.Throws<ArgumentException>(() => Invoke((UriQueryString)receiver, method, arguments));
                    else
                    {
                        Assert.Contains(error.GetString(), new[] { "Carbon\\Exceptions\\InvalidFormatException", "Carbon\\Exceptions\\InvalidIntervalException", "Carbon\\Exceptions\\OutOfRangeException", "DateMalformedIntervalStringException", "Exception" });
                        Assert.Throws<FormatException>(() => Invoke((UriQueryString)receiver, method, arguments));
                    }
                }
                else if (method == "date")
                {
                    Assert.Equal("Carbon\\Exceptions\\InvalidFormatException", error.GetString());
                    Assert.Throws<FormatException>(() => Invoke((UriQueryString)receiver, method, arguments));
                }
                else if (method is "uuid" or "ulid")
                {
                    Assert.Contains(error.GetString(), new[] { "InvalidArgumentException", "Ramsey\\Uuid\\Exception\\InvalidUuidStringException", "Symfony\\Component\\Uid\\Exception\\InvalidArgumentException" });
                    Assert.Throws<FormatException>(() => Invoke((UriQueryString)receiver, method, arguments));
                }
                else
                {
                    Assert.Contains(error.GetString(), new[] { "InvalidArgumentException", "TypeError" });
                    Assert.Throws<ArgumentException>(() => Invoke((UriQueryString)receiver, method, arguments));
                }
                continue;
            }
            var result = receiver is UriValue value ? UriValueTests.Invoke(value, method, arguments) : Invoke((UriQueryString)receiver, method, arguments);
            var expected = step.GetProperty("result");
            foreach (var callback in arguments.OfType<CallbackProbe>()) callback.Verify();
            UriValueTests.Compare(expected, result, source + ": " + method);
            if (expected.ValueKind == JsonValueKind.Object && expected.GetProperty("type").GetString() is "uri" or "uri-query") instances[expected.GetProperty("id").GetInt32()] = result!;
        }
    }
    private static object? Invoke(UriQueryString query, string method, object?[] arguments)
    {
        string[] Keys() => arguments.Length == 1 && arguments[0] is Dictionary<string, object?> keys ? keys.Values.Cast<string>().ToArray() : arguments.Cast<string>().ToArray();
        bool Strict() => arguments.Length > 2 && (bool)arguments[2]!;
        object? Fallback(object? otherwise = null) => arguments.Length > 1 ? arguments[1] : otherwise;
        double? Number(object? value) => value is null ? null : Convert.ToDouble(value, CultureInfo.InvariantCulture);
        return method switch
        {
            "value" or "__toString" => query.Value(),
            "decode" => query.DecodeUtf8(),
            "toArray" => query.ToArray(),
            "all" => arguments.Length == 0 ? query.All() : arguments[0] is string first ? query.All(first, Keys().Skip(1).ToArray()) : query.All(Keys()),
            "get" => query.Get(arguments.Length > 0 ? (string?)arguments[0] : null, arguments.Length > 1 ? arguments[1] : null),
            "has" => query.Has(Keys()), "exists" => query.Exists(Keys()), "missing" => query.Missing(Keys()), "hasAny" => query.HasAny(Keys()),
            "filled" => query.Filled(Keys()), "isNotFilled" => query.IsNotFilled(Keys()), "anyFilled" => query.AnyFilled(Keys()),
            "only" => query.Only(Keys()), "except" => query.Except(Keys()),
            "array" => arguments.Length == 0 ? query.Array() : arguments[0] is string key ? query.Array(key) : query.Array(Keys()),
            "collect" => arguments.Length == 0 ? query.Collect() : arguments[0] is string key ? query.Collect(key) : query.Collect(Keys()),
            "string" or "str" => query.String((string)arguments[0]!, Fallback() is CallbackProbe textCallback ? new Func<object?>(() => textCallback.Call()) : Fallback(), Strict()),
            "integer" => Fallback() is CallbackProbe integerCallback ? query.IntegerOrElse((string)arguments[0]!, () => (long?)integerCallback.Call(), Strict()) : query.Integer((string)arguments[0]!, (long?)Fallback(0L), Strict()),
            "float" => Fallback() is CallbackProbe floatCallback ? query.FloatOrElse((string)arguments[0]!, () => Number(floatCallback.Call()), Strict()) : query.Float((string)arguments[0]!, Number(Fallback(0d)), Strict()),
            "boolean" => Fallback() is CallbackProbe booleanCallback ? query.BooleanOrElse((string)arguments[0]!, () => (bool?)booleanCallback.Call(), Strict()) : query.Boolean((string?)arguments[0], (bool?)Fallback(false), Strict()),
            "clamp" => query.Clamp((string)arguments[0]!, Number(arguments[1])!.Value, Number(arguments[2])!.Value, arguments.Length > 3 ? Number(arguments[3])!.Value : 0),
            "whenHas" => query.WhenHas((string)arguments[0]!, value => ((CallbackProbe)arguments[1]!).Call(value), arguments.Length > 2 ? () => ((CallbackProbe)arguments[2]!).Call() : null),
            "whenFilled" => query.WhenFilled((string)arguments[0]!, value => ((CallbackProbe)arguments[1]!).Call(value), arguments.Length > 2 ? () => ((CallbackProbe)arguments[2]!).Call() : null),
            "whenMissing" => query.WhenMissing((string)arguments[0]!, value => ((CallbackProbe)arguments[1]!).Call(value), arguments.Length > 2 ? () => ((CallbackProbe)arguments[2]!).Call() : null),
            "uuid" => query.Uuid((string)arguments[0]!), "ulid" => query.Ulid((string)arguments[0]!),
            "date" => query.Date((string)arguments[0]!, arguments.Length > 1 ? (string?)arguments[1] : null, arguments.Length > 2 ? arguments[2] : null),
            "interval" => query.Interval((string)arguments[0]!, arguments.Length > 1 ? arguments[1] : null),
            "enum" => query.Enum((string)arguments[0]!, ReferenceEnumType((string)arguments[1]!), arguments.Length > 2 ? arguments[2] is CallbackProbe enumFallback ? new Func<object?>(() => enumFallback.Call()) : arguments[2] : null),
            "enums" => query.Enums((string)arguments[0]!, ReferenceEnumType((string)arguments[1]!)),
            "whenEnum" => query.WhenEnum((string)arguments[0]!, ReferenceEnumType((string)arguments[1]!), value => ((CallbackProbe)arguments[2]!).Call(value), arguments.Length > 3 ? () => ((CallbackProbe)arguments[3]!).Call() : null),
            _ => throw new InvalidOperationException("Unknown query operation: " + method)
        };
    }
    internal static Type ReferenceEnumType(string name) => name.Split('\\')[^1] switch
    {
        "Unit" => typeof(IntervalUnit),
        "NumericTextEnum" => typeof(FluentEnumContractTests.NumericTextEnum),
        "TestStringBackedEnum" => typeof(TestStringBackedEnum),
        "TestIntegerBackedEnum" => typeof(TestIntegerBackedEnum),
        "TestEmptyStringBackedEnum" => typeof(TestEmptyStringBackedEnum),
        // CLR enums all have an underlying integer. A non-enum type represents PHP's unsupported unit enum.
        "TestEnum" => typeof(object),
        _ => throw new InvalidOperationException("Unknown reference enum type: " + name)
    };
    private enum TestStringBackedEnum { [JsonStringEnumMemberName("A")] A, [JsonStringEnumMemberName("B")] B }
    private enum TestIntegerBackedEnum { minus_1 = -1, zero = 0, plus_1 = 1 }
    private enum TestEmptyStringBackedEnum { [JsonStringEnumMemberName("")] Empty }
    private sealed class CallbackProbe(JsonElement observation)
    {
        private int calls;
        internal object? Call(params object?[] arguments)
        {
            var expected = observation.GetProperty("calls")[calls++];
            var expectedArguments = expected.GetProperty("arguments").EnumerateArray().ToArray();
            Assert.Equal(expectedArguments.Length, arguments.Length);
            for (var index = 0; index < arguments.Length; index++) UriValueTests.Compare(expectedArguments[index], arguments[index], "callback input");
            return UriValueTests.Decode(expected.GetProperty("result"));
        }
        internal void Verify() => Assert.Equal(observation.GetProperty("calls").GetArrayLength(), calls);
    }
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "uri-query.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static byte[] Bytes(object value) => value switch { byte[] raw => raw, string text => Encoding.UTF8.GetBytes(text), _ => throw new InvalidOperationException("Expected query byte string.") };
    private static void Compare(JsonElement expected, object? actual)
    {
        if (expected.GetProperty("type").GetString() == "bytes") { Assert.Equal(Convert.FromBase64String(expected.GetProperty("raw").GetString()!), Bytes(actual!)); return; }
        var array = Assert.IsType<PhpValueArray>(actual).ToArray();
        var entries = expected.GetProperty("entries").EnumerateArray().ToArray(); Assert.Equal(entries.Length, array.Length);
        for (var index = 0; index < entries.Length; index++)
        {
            var key = entries[index].GetProperty("key");
            if (key.TryGetProperty("integer", out var integer)) Assert.Equal(integer.GetInt64(), array[index].Key);
            else Assert.Equal(Convert.FromBase64String(key.GetProperty("raw").GetString()!), Bytes(array[index].Key));
            Compare(entries[index].GetProperty("value"), array[index].Value);
        }
    }
    [Theory]
    [MemberData(nameof(Cases))]
    public void ParsingMatchesPinnedLaravel(int index, string json)
    {
        Assert.True(index >= 0); using var fixture = JsonDocument.Parse(json); var row = fixture.RootElement;
        var raw = Convert.FromBase64String(row.GetProperty("raw").GetString()!);
        var uri = new UriValue(Encoding.ASCII.GetBytes("https://example.com/?").Concat(raw).ToArray().AsSpan());
        var query = uri.Query();
        if (row.TryGetProperty("error", out _)) { Assert.Throws<OverflowException>(() => query.ToArrayUtf8()); return; }
        Assert.Equal(Convert.FromBase64String(row.GetProperty("value").GetString()!), Encoding.ASCII.GetBytes(query.Value()));
        Assert.Equal(Convert.FromBase64String(row.GetProperty("decoded").GetString()!), query.DecodeUtf8());
        Compare(row.GetProperty("array"), query.ToArrayUtf8());
    }
}
