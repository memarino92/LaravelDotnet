using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.ConsoleSupport;
using LaravelDotnet.ConsoleSupport.Attributes;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleDispatchTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-dispatch.json")));
        foreach (var row in fixture.RootElement.GetProperty("executions").EnumerateArray()) yield return [row.GetRawText()];
    }
    public static IEnumerable<object[]> LookupCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-dispatch.json")));
        foreach (var row in fixture.RootElement.GetProperty("lookups").EnumerateArray()) yield return [row.GetRawText()];
    }
    public static IEnumerable<object[]> VersionCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-dispatch.json")));
        foreach (var row in fixture.RootElement.GetProperty("versions").EnumerateArray()) yield return [row.GetRawText()];
    }
    [Theory, MemberData(nameof(VersionCases))]
    public async Task UnknownEmptyStyledAndUnicodeVersionsMatchNative(string reference)
    {
        using var fixture = JsonDocument.Parse(reference); var row = fixture.RootElement; var trace = new Trace();
        using var services = new ServiceCollection().BuildServiceProvider(); using var application = new ConsoleApplication(services, version: row.GetProperty("version").GetString()!);
        application.Add(new DispatchCommand(trace));
        Assert.Equal(row.GetProperty("status").GetInt32(), await application.CallAsync("dispatch --version"));
        Assert.Equal(row.GetProperty("output").GetString(), application.Output().Replace("\r\n", "\n", StringComparison.Ordinal));
        Assert.Equal(row.GetProperty("runs").GetInt32(), trace.Runs);
    }
    [Theory, MemberData(nameof(LookupCases))]
    public void HasMaterializesLazyCommandsCachesSuccessAndRetriesFailedConstruction(string reference)
    {
        using var fixture = JsonDocument.Parse(reference); var trace = new Trace();
        using var services = new ServiceCollection().AddSingleton(trace).BuildServiceProvider(); using var application = new ConsoleApplication(services);
        application.Resolve<LazyCommand>(); application.Resolve<BrokenCommand>();
        foreach (var row in fixture.RootElement.EnumerateArray())
        {
            object? actual = null;
            var failure = Record.Exception(() => actual = row.GetProperty("method").GetString() == "has" ? application.Has(row.GetProperty("name").GetString()!) : application.Get(row.GetProperty("name").GetString()!).Definition.Name);
            if (row.GetProperty("error").ValueKind == JsonValueKind.Null) { Assert.Null(failure); Equal(row.GetProperty("value"), actual); }
            else { Assert.IsType<InvalidOperationException>(failure); Assert.Equal(row.GetProperty("error").GetProperty("cause").GetString(), failure.Message); }
            Assert.Equal(row.GetProperty("constructed").GetInt32(), trace.Constructed);
        }
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task ApplicationHelpAndVersionDispatchMatchNative(string reference)
    {
        using var fixture = JsonDocument.Parse(reference); var row = fixture.RootElement; var trace = new Trace();
        using var services = new ServiceCollection().AddSingleton(trace).BuildServiceProvider();
        await using var application = new ConsoleApplication(services, version: "testing") { Invocation = "php dispatch-app", Shell = "" };
        application.Add(new DispatchCommand(trace)); application.Resolve<BrokenCommand>(); application.Resolve<LazyCommand>(); int? status = null;
        var failure = await Record.ExceptionAsync(async () =>
        {
            if (row.GetProperty("kind").GetString() == "line") status = await application.CallAsync(row.GetProperty("input").GetString()!);
            else
            {
                var source = row.GetProperty("input");
                var values = source.ValueKind == JsonValueKind.Object ? source.EnumerateObject().ToDictionary(value => value.Name, value => Value(value.Value)) : source.EnumerateArray().Select((value, index) => new KeyValuePair<string, object?>(index.ToString(System.Globalization.CultureInfo.InvariantCulture), Value(value))).ToDictionary();
                status = await application.CallValuesAsync("dispatch", values);
            }
        });
        var expectedError = row.GetProperty("error");
        if (expectedError.ValueKind == JsonValueKind.Null) { Assert.Null(failure); Assert.Equal(row.GetProperty("status").GetInt32(), status); }
        else
        {
            if (expectedError.GetProperty("type").GetString() == "EntryNotFoundException")
            {
                Assert.IsType<InvalidOperationException>(failure);
                Assert.Equal(expectedError.GetProperty("cause").GetString(), failure.Message);
            }
            else
            {
                if (expectedError.GetProperty("type").GetString() == "CommandNotFoundException") Assert.IsType<CommandNotFoundException>(failure);
                else if (expectedError.GetProperty("type").GetString() == "InvalidOptionException") Assert.IsType<CommandInputException>(failure);
                else Assert.IsType<ArgumentException>(failure);
                Assert.Equal(expectedError.GetProperty("message").GetString(), failure!.Message);
            }
        }
        Assert.Equal(row.GetProperty("runs").GetInt32(), trace.Runs); Assert.Equal(row.GetProperty("constructed").GetInt32(), trace.Constructed);
        Equal(row.GetProperty("arguments"), trace.Arguments); Equal(row.GetProperty("options"), trace.Options);
        var actual = application.Output().Replace("\r\n", "\n", StringComparison.Ordinal); var expected = row.GetProperty("output").GetString();
        Assert.True(actual == expected, "Input: " + row.GetProperty("input").GetRawText() + "\nExpected: " + JsonSerializer.Serialize(expected) + "\nActual: " + JsonSerializer.Serialize(actual));
    }
    private static object? Value(JsonElement value) => value.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.Null => null, JsonValueKind.Number => value.GetInt64(), _ => value.GetString() };
    private static void Equal(JsonElement expected, object? actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(actual)), expected.GetRawText() + " != " + JsonSerializer.Serialize(actual));

    [Fact]
    public async Task CanceledVersionCallLeavesLazyCommandsAndPreviousOutputUntouched()
    {
        var trace = new Trace(); using var services = new ServiceCollection().AddSingleton(trace).BuildServiceProvider(); using var application = new ConsoleApplication(services);
        application.Add(new DispatchCommand(trace)); application.Resolve<BrokenCommand>();
        Assert.Equal(9, await application.CallAsync("dispatch"));
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => application.CallAsync("broken --version", cancellationToken: cancellation.Token).AsTask());
        Assert.Equal(0, trace.Constructed); Assert.Equal("handled:(null)" + Environment.NewLine, application.Output());
        Assert.Equal(0, await application.CallAsync("dispatch --version"));
        Assert.Equal("Laravel Framework 1.0.0" + Environment.NewLine, application.Output());
    }
    [Fact]
    public async Task TokenVersionCallsEnumerateSuppliedTokensOnce()
    {
        var trace = new Trace(); using var services = new ServiceCollection().AddSingleton(trace).BuildServiceProvider(); using var application = new ConsoleApplication(services);
        application.Add(new DispatchCommand(trace)); var enumerations = 0;
        IEnumerable<string> Tokens() { enumerations++; yield return "--version"; }
        Assert.Equal(0, await application.CallTokensAsync("dispatch", Tokens()));
        Assert.Equal(1, enumerations); Assert.Equal(0, trace.Runs);
        Assert.Throws<ArgumentException>(() => application.CallTokensAsync("dispatch", new[] { "--version", null! }));
    }

    public sealed class Trace
    {
        public int Runs; public int Constructed;
        public Dictionary<string, object?>? Arguments; public Dictionary<string, object?>? Options;
    }
    [Signature("dispatch {name?} {--flag} {--value=}", Aliases = ["dispatch-alias"])]
    public sealed class DispatchCommand(Trace trace) : Command
    {
        protected override string CommandDescription => "Run a tracked command";
        protected override string CommandHelp => "Tracks execution of %command.name%.";
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken)
        { trace.Runs++; trace.Arguments = Arguments(); trace.Options = Options(); Line("handled:" + (Argument("name") as string ?? "(null)")); return ValueTask.FromResult(9); }
    }
    [Signature("broken")]
    public sealed class BrokenCommand : Command
    {
        public BrokenCommand(Trace trace) { trace.Constructed++; throw new InvalidOperationException("broken constructor"); }
    }
    [Signature("lazy")]
    public sealed class LazyCommand : Command
    {
        private readonly Trace trace;
        public LazyCommand(Trace trace) { this.trace = trace; trace.Constructed++; }
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken)
        { trace.Runs++; trace.Arguments = Arguments(); trace.Options = Options(); return ValueTask.FromResult(0); }
    }
}
