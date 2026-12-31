using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class FluentEnumContractTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "fluent-enums.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void EnumAccessMatchesPinnedLaravel(int index, string json)
    {
        Assert.True(index >= 0); using var fixture = JsonDocument.Parse(json);
        var instances = new Dictionary<int, Fluent>();
        foreach (var step in fixture.RootElement.GetProperty("events").EnumerateArray())
        {
            var id = step.GetProperty("id").GetInt32();
            if (step.GetProperty("op").GetString() == "new-fluent")
            { instances[id] = new Fluent((Dictionary<string, object?>)UriValueTests.Decode(step.GetProperty("attributes"))!); continue; }
            var method = step.GetProperty("method").GetString()!;
            var arguments = step.GetProperty("arguments").EnumerateArray().Select(argument => argument.ValueKind == JsonValueKind.Object && argument.GetProperty("type").GetString() == "callback" ? new CallbackProbe(argument) : UriValueTests.Decode(argument)).ToArray();
            var data = instances[id]; var path = (string)arguments[0]!; var type = UriQueryStringTests.ReferenceEnumType((string)arguments[1]!);
            object? Fallback(int position) => arguments.Length > position ? arguments[position] is CallbackProbe callback ? callback.Call() : arguments[position] : null;
            object? Invoke() => method switch
            {
                "enum" => data.Enum(path, type, arguments.Length > 2 && arguments[2] is CallbackProbe ? new Func<object?>(() => Fallback(2)) : Fallback(2)),
                "enums" => data.Enums(path, type),
                "whenEnum" => data.WhenEnum(path, type, value => ((CallbackProbe)arguments[2]!).Call(value), arguments.Length > 3 ? () => Fallback(3) : null),
                _ => throw new InvalidOperationException(method)
            };
            if (step.TryGetProperty("error", out var error))
            {
                Assert.Contains(error.GetString(), new[] { "TypeError", "ValueError" });
                Assert.Throws<ArgumentException>(() => Invoke()); continue;
            }
            var actual = Invoke(); var expected = step.GetProperty("result");
            foreach (var callback in arguments.OfType<CallbackProbe>()) callback.Verify();
            if (expected.ValueKind == JsonValueKind.Object && expected.GetProperty("type").GetString() == "fluent") Assert.Same(instances[expected.GetProperty("id").GetInt32()], actual);
            else UriValueTests.Compare(expected, actual, "Fluent enum " + index + " " + method);
        }
    }
    [Fact]
    public void GenericAndRuntimeAccessorsPreserveZeroAndEvaluateFallbacksLazily()
    {
        var data = new Fluent().Set("day", false).Set("bad", "invalid").Set("bytes", new byte[] { 0xff });
        Assert.Equal(DayOfWeek.Sunday, data.Enum<DayOfWeek>("day", () => throw new InvalidOperationException()));
        Assert.Equal(DayOfWeek.Monday, data.Enum<DayOfWeek>("missing", () => DayOfWeek.Monday));
        Assert.Throws<ArgumentException>(() => data.Enum<DayOfWeek>("bad"));
        Assert.Equal(DayOfWeek.Sunday, data.Enum("day", typeof(DayOfWeek), new Func<object?>(() => throw new InvalidOperationException())));
        Assert.Same(data, data.WhenEnum("day", typeof(DayOfWeek), _ => false));
        Assert.Equal(new byte[] { 0xff }, data.Array("bytes")["0"]);
    }
    internal enum NumericTextEnum
    {
        [System.Text.Json.Serialization.JsonStringEnumMemberName("0")] Zero,
        [System.Text.Json.Serialization.JsonStringEnumMemberName("1")] One,
        [System.Text.Json.Serialization.JsonStringEnumMemberName("-1")] MinusOne
    }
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
}
