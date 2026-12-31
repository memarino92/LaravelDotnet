using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringDumpingTests
{
    private static object? Decode(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number => value.TryGetInt64(out var number) ? (object)number : value.GetDouble(),
        _ => value.GetProperty("type").GetString() == "bytes" ? Convert.FromBase64String(value.GetProperty("raw").GetString()!) :
            value.GetProperty("entries").EnumerateArray().ToDictionary(entry => entry.GetProperty("key").GetString()!, entry => Decode(entry.GetProperty("value"))),
    };
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-dumping.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(Cases))]
    public void DumpCallsMatchPinnedLaravel(string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var expected = row.GetProperty("calls").EnumerateArray().ToArray();
        var index = 0;
        var previous = VarDumper.SetHandler((value, label) =>
        {
            var call = expected[index++];
            Assert.Equal(call.GetProperty("label").GetString(), label);
            var wanted = Decode(call.GetProperty("value"));
            if (wanted is byte[] bytes) Assert.Equal(bytes, value is string text ? Encoding.UTF8.GetBytes(text) : Assert.IsType<byte[]>(value));
            else Assert.Equal(wanted, value);
            return "ignored callback result";
        });
        try
        {
            var input = Convert.FromBase64String(row.GetProperty("raw").GetString()!);
            var text = new Stringable(input.AsSpan());
            var arguments = row.GetProperty("arguments").EnumerateArray().Select(Decode).ToArray();
            Assert.True(row.GetProperty("same").GetBoolean()); Assert.Same(text, text.Dump(arguments));
            Assert.Equal(input, text.ToBytes()); Assert.Equal(expected.Length, index);
        }
        finally { VarDumper.SetHandler(previous); }
    }
    [Fact]
    public void HandlerReplacementReturnsPreviousHandlerAndTakesEffectBetweenValues()
    {
        var calls = new List<string?>();
        DumpHandler replacement = (_, label) => { calls.Add("replacement:" + label); return 17; };
        DumpHandler initial = (_, label) => { calls.Add("initial:" + label); VarDumper.SetHandler(replacement); return null; };
        var previous = VarDumper.SetHandler(initial);
        try
        {
            var text = new Stringable("value"); Assert.Same(text, text.Dump("one", "two"));
            Assert.Equal(new[] { "initial:1", "replacement:2", "replacement:3" }, calls);
            Assert.Equal(17, VarDumper.Dump("value"));
            Assert.Same(replacement, VarDumper.SetHandler(initial));
        }
        finally { VarDumper.SetHandler(previous); }
    }
    [Fact]
    public void HandlerFailuresStopTheSequenceAndRawCopiesCannotMutateTheReceiver()
    {
        var input = new byte[] { 0xff, 0 };
        var text = new Stringable(input.AsSpan());
        var failure = new InvalidOperationException("dump failure"); var calls = 0;
        var previous = VarDumper.SetHandler((value, _) =>
        {
            calls++; Assert.IsType<byte[]>(value)[0] = 0; throw failure;
        });
        try
        {
            Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => text.Dump("unreached")));
            Assert.Equal(1, calls); Assert.Equal(input, text.ToBytes());
        }
        finally { VarDumper.SetHandler(previous); }
    }
    [Fact]
    public async Task HandlerSettingsAreInheritedAndIsolatedAcrossExecutionFlows()
    {
        DumpHandler parent = (_, _) => "parent";
        var previous = VarDumper.SetHandler(parent);
        try
        {
            var values = await Task.WhenAll(Enumerable.Range(0, 8).Select(index => Task.Run(async () =>
            {
                Assert.Equal("parent", VarDumper.Dump(null));
                VarDumper.SetHandler((_, _) => index); await Task.Yield();
                return VarDumper.Dump(null);
            })));
            Assert.Equal(Enumerable.Range(0, 8).Cast<object>(), values);
            Assert.Equal("parent", VarDumper.Dump(null));
        }
        finally { VarDumper.SetHandler(previous); }
    }
    [Fact]
    public void ConsoleHandlersRenderClrValuesAndHonorTheWritersNewline()
    {
        using var writer = new StringWriter { NewLine = "\n" };
        var handler = VarDumper.CreateConsoleHandler(writer);
        Assert.Null(handler("value", null)); Assert.Null(handler(123, "2"));
        Assert.Null(handler(null, "3")); Assert.Null(handler(new byte[] { 0xff }, null));
        Assert.Null(handler(double.NaN, null));
        Assert.Equal("\"value\"\n2: 123\n3: null\n\"/w==\"\n\"NaN\"\n", writer.ToString());
        Assert.Throws<ArgumentNullException>(() => VarDumper.CreateConsoleHandler(null!));
    }
    [Fact]
    public void ExtraArgumentsKeepTheirObjectIdentityAndDerivedReceiversReturnThemselves()
    {
        var argument = new object(); var calls = new List<object?>();
        var previous = VarDumper.SetHandler((value, _) => { calls.Add(value); return null; });
        try
        {
            var text = new DerivedStringable(); Assert.Same(text, text.Dump(argument));
            Assert.Equal("source", calls[0]); Assert.Same(argument, calls[1]);
            Assert.Throws<ArgumentNullException>(() => text.Dump(null!)); Assert.Equal(2, calls.Count);
        }
        finally { VarDumper.SetHandler(previous); }
    }
    private sealed class DerivedStringable() : Stringable("source");
}
