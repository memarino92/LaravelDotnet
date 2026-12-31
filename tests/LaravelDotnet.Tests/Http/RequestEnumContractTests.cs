using System.Text.Json;
using System.Text;
using Microsoft.AspNetCore.Http;
using LaravelDotnet.Support;
using LaravelDotnet.Http;
using LaravelDotnet.Tests.Support;
using Xunit;

namespace LaravelDotnet.Tests.Http;

public sealed class RequestEnumContractTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "request-enums.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void EnumAccessMatchesPinnedLaravel(int index, string json)
    {
        Assert.True(index >= 0); using var fixture = JsonDocument.Parse(json);
        var instances = new Dictionary<int, RequestInput>();
        foreach (var step in fixture.RootElement.GetProperty("events").EnumerateArray())
        {
            var id = step.GetProperty("id").GetInt32();
            if (step.GetProperty("op").GetString() == "new-request")
            { instances[id] = new RequestInput((Dictionary<string, object?>)UriValueTests.Decode(step.GetProperty("attributes"))!, new(StringComparer.Ordinal), new(StringComparer.Ordinal), true, new Dictionary<string, object?>()); continue; }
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
            if (expected.ValueKind == JsonValueKind.Object && expected.GetProperty("type").GetString() == "request") Assert.Same(instances[expected.GetProperty("id").GetInt32()], actual);
            else UriValueTests.Compare(expected, actual, "Request enum " + index + " " + method);
        }
    }
    [Fact]
    public async Task GenericAndRuntimeEnumsReadCombinedInputAndKeepDefaultsLazy()
    {
        var request = new DefaultHttpContext().Request;
        request.Method = "POST"; request.ContentType = "application/json";
        request.QueryString = new QueryString("?nested[day]=3");
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes("{\"nested\":{\"day\":false,\"days\":[null,false,1]},\"bad\":\"invalid\"}"));
        var input = await request.ReadLaravelInputAsync();
        Assert.Equal(DayOfWeek.Sunday, input.Enum<DayOfWeek>("nested.day", () => throw new InvalidOperationException()));
        Assert.Equal(DayOfWeek.Sunday, input.Enum("nested.day", typeof(DayOfWeek), new Func<object?>(() => throw new InvalidOperationException())));
        Assert.Equal(new[] { DayOfWeek.Sunday, DayOfWeek.Sunday, DayOfWeek.Monday }, input.Enums<DayOfWeek>("nested.days").Values);
        Assert.Same(input, input.WhenEnum("nested.day", typeof(DayOfWeek), _ => false));
        Assert.Throws<ArgumentException>(() => input.Enum<DayOfWeek>("bad", () => throw new InvalidOperationException()));
        Assert.Equal(DayOfWeek.Friday, input.Enum<DayOfWeek>("missing", () => DayOfWeek.Friday));
        Assert.Equal("fallback", input.Enum("nested.day", typeof(object), new Func<object?>(() => "fallback")));
        Assert.Empty(input.Enums("nested.days", typeof(object)));
        input.Merge(new Dictionary<string, object?> { ["changed"] = 1 });
        Assert.Equal(DayOfWeek.Monday, input.Enum<DayOfWeek>("changed"));
        Assert.Equal(0, request.Body.Position);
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
