using System.Globalization;
using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using LaravelDotnet.Support;
using LaravelDotnet.Tests.Support;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class CommandInputContractTests
{
    [Fact]
    public void ObservationInventoryRetainsEveryOriginalMethodAndAssertion()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-input-contract.json")));
        using var bindings = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-input.json")));
        var cases = fixture.RootElement.GetProperty("cases").EnumerateArray().ToArray();
        Assert.Equal(bindings.RootElement.GetProperty("integrationMethods").EnumerateArray().Select(value => value.GetString()), cases.Select(value => value.GetProperty("source").GetString()));
        Assert.Equal(28, cases.Length);
        Assert.Equal(419, cases.Sum(value => value.GetProperty("assertions").GetInt32()));
        Assert.Equal(412, cases.Sum(value => value.GetProperty("events").EnumerateArray().Count(step => step.GetProperty("op").GetString() == "call")));
    }
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-input-contract.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
            yield return [row.GetProperty("source").GetString()!, fixture.RootElement.GetProperty("now").GetString()!, row.GetRawText()];
    }

    [Theory, MemberData(nameof(Cases))]
    public void OriginalSharedContractReadsAndCallbacks(string source, string now, string reference)
    {
        using var fixture = JsonDocument.Parse(reference);
        Assert.True(fixture.RootElement.GetProperty("assertions").GetInt32() > 0);
        var previous = Date.SetTimeProvider(new FixedClock(DateTimeOffset.Parse(now, CultureInfo.InvariantCulture)));
        var inputs = new Dictionary<int, CommandInput>();
        try
        {
            foreach (var step in fixture.RootElement.GetProperty("events").EnumerateArray())
            {
                var id = step.GetProperty("id").GetInt32();
                if (step.GetProperty("op").GetString() == "new-input")
                {
                    inputs[id] = new CommandInput((Dictionary<string, object?>)Decode(step.GetProperty("attributes"))!);
                    continue;
                }
                var arguments = step.GetProperty("arguments").EnumerateArray().Select(value =>
                    value.ValueKind == JsonValueKind.Object && value.GetProperty("type").GetString() == "callback" ? new CallbackProbe(value) : Decode(value)).ToArray();
                var method = step.GetProperty("method").GetString()!;
                object? Invoke() => InvokeInput(inputs[id], method, arguments);
                if (step.TryGetProperty("error", out var error))
                {
                    Assert.Contains(error.GetString(), new[] { "InvalidArgumentException", "InvalidFormatException", "InvalidUuidStringException", "ValueError", "TypeError" });
                    var failure = Record.Exception(Invoke);
                    Assert.True(failure is ArgumentException or FormatException, source + ": " + method + ": " + failure);
                }
                else
                {
                    var actual = Invoke(); var expected = step.GetProperty("result");
                    if (expected.ValueKind == JsonValueKind.Object && expected.GetProperty("type").GetString() == "command-input")
                        Assert.Same(inputs[expected.GetProperty("id").GetInt32()], actual);
                    else UriValueTests.Compare(expected, actual, source + ": " + method);
                }
                foreach (var callback in arguments.OfType<CallbackProbe>()) callback.Verify();
            }
        }
        finally { Date.SetTimeProvider(previous); }
    }

    private static object? InvokeInput(CommandInput input, string method, object?[] args)
    {
        object? Arg(int index, object? fallback = null) => args.Length > index ? args[index] : fallback;
        object? Value(int index, object? fallback = null) => Arg(index, fallback) is CallbackProbe callback ? callback.Call() : Arg(index, fallback);
        var key = Arg(0) as string ?? "";
        var strict = Arg(2) is true;
        string[] Keys() => args.Length == 1 && args[0] is Dictionary<string, object?> map ? map.Values.Cast<string>().ToArray() : args.Cast<string>().ToArray();
        Func<object?>? Fallback(int index) => args.Length > index ? () => Value(index) : null;
        Func<object?, object?> Callback(int index) => value => ((CallbackProbe)args[index]!).Call(value);
        return method switch
        {
            "exists" => input.Exists(Keys()), "has" => input.Has(Keys()), "hasAny" => input.HasAny(Keys()),
            "filled" => input.Filled(Keys()), "isNotFilled" => input.IsNotFilled(Keys()), "anyFilled" => input.AnyFilled(Keys()), "missing" => input.Missing(Keys()),
            "whenHas" => input.WhenHas(key, Callback(1), Fallback(2)),
            "whenFilled" => input.WhenFilled(key, Callback(1), Fallback(2)),
            "whenMissing" => input.WhenMissing(key, Callback(1), Fallback(2)),
            "str" or "string" => Arg(1) is CallbackProbe ? input.StringOrElse(key, () => (string?)Value(1), strict) : input.String(key, (string?)Arg(1), strict),
            "boolean" => Arg(1) is CallbackProbe ? input.BooleanOrElse(key, () => (bool?)Value(1), strict) : input.Boolean(key, (bool?)Arg(1, false), strict),
            "integer" => Arg(1) is CallbackProbe ? input.IntegerOrElse(key, () => (long?)Value(1), strict) : input.Integer(key, (long?)Arg(1, 0L), strict),
            "float" => Arg(1) is CallbackProbe ? input.FloatOrElse(key, () => Number(Value(1)), strict) : input.Float(key, Number(Arg(1, 0d)), strict),
            "clamp" => input.Clamp(key, Number(Arg(1))!.Value, Number(Arg(2))!.Value, Number(Arg(3, 0d))!.Value),
            "date" => input.Date(key, (string?)Arg(1), Arg(2)), "interval" => input.Interval(key, Arg(1)),
            "uuid" => input.Uuid(key), "ulid" => input.Ulid(key),
            "enum" => input.Enum(key, UriQueryStringTests.ReferenceEnumType((string)args[1]!), Arg(2) is CallbackProbe ? new Func<object?>(() => Value(2)) : Arg(2)),
            "enums" => input.Enums(key, UriQueryStringTests.ReferenceEnumType((string)args[1]!)),
            "whenEnum" => input.WhenEnum(key, UriQueryStringTests.ReferenceEnumType((string)args[1]!), value => ((CallbackProbe)args[2]!).Call(value), Fallback(3)),
            "array" => args.Length == 0 || args[0] is null ? input.Array() : args[0] is string ? input.Array(key) : input.Array(Keys()),
            "collect" => args.Length == 0 || args[0] is null ? input.Collect() : args[0] is string ? input.Collect(key) : input.Collect(Keys()),
            "only" => input.Only(Keys()), "except" => input.Except(Keys()), "all" => input.All(Keys()),
            _ => throw new InvalidOperationException("Unmapped native command-input method: " + method)
        };
    }

    private static double? Number(object? value) => value is null ? null : Convert.ToDouble(value, CultureInfo.InvariantCulture);
    private static object? Decode(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object && value.GetProperty("type").GetString() is "array" or "collection")
        {
            var entries = value.GetProperty("entries").EnumerateArray().ToDictionary(entry => entry.GetProperty("key").GetString()!, entry => Decode(entry.GetProperty("value")), StringComparer.Ordinal);
            return value.GetProperty("type").GetString() == "collection" ? new Collection(entries) : entries;
        }
        return UriValueTests.Decode(value);
    }
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
    private sealed class CallbackProbe(JsonElement observation)
    {
        private int calls;
        internal object? Call(params object?[] arguments)
        {
            var expected = observation.GetProperty("calls")[calls++];
            var values = expected.GetProperty("arguments").EnumerateArray().ToArray();
            Assert.Equal(values.Length, arguments.Length);
            for (var index = 0; index < values.Length; index++) UriValueTests.Compare(values[index], arguments[index], "command callback input");
            return Decode(expected.GetProperty("result"));
        }
        internal void Verify() => Assert.Equal(observation.GetProperty("calls").GetArrayLength(), calls);
    }
}
