using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.ConsoleSupport;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleInteractivityTests
{
    public static IEnumerable<object[]> Cases() => Rows("cases");
    public static IEnumerable<object[]> NestedCases() => Rows("nested");
    public static IEnumerable<object[]> TreeCases() => Rows("trees");
    private static IEnumerable<object[]> Rows(string name)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-interactivity.json")));
        foreach (var row in fixture.RootElement.GetProperty(name).EnumerateArray()) yield return [row.GetRawText()];
    }
    private static Dictionary<string, object?> Values(JsonElement value) => value.ValueKind == JsonValueKind.Array
        ? value.EnumerateArray().Select((item, index) => KeyValuePair.Create(index.ToString(System.Globalization.CultureInfo.InvariantCulture), Value(item))).ToDictionary()
        : value.EnumerateObject().ToDictionary(pair => pair.Name, pair => Value(pair.Value));
    private static object? Value(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null, JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.String => value.GetString(), _ => throw new InvalidOperationException(),
    };
    [Theory, MemberData(nameof(Cases))]
    public async Task PromptDefaultsRawFlagsAndStreamConsumptionMatchLaravel(string reference)
    {
        using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        var trace = new Trace(); using var services = new ServiceCollection().BuildServiceProvider();
        await using var app = new ConsoleApplication(services) { ShellVerbosity = row.GetProperty("shell").GetInt32() };
        var command = new Probe(trace, row.GetProperty("mode").GetString()!, row.GetProperty("fallback").GetString()); app.Add(command);
        using var reader = new StringReader("0\nunused\n"); using var buffer = new StringWriter();
        using var writer = new OutputStyle(buffer) { Verbosity = (ConsoleVerbosity)row.GetProperty("initial").GetInt32() };
        int? status = null;
        var error = await Record.ExceptionAsync(async () =>
        {
            status = row.GetProperty("kind").GetString() == "line" ? await app.CallAsync(row.GetProperty("input").GetString()!, output: writer, input: reader)
                : await app.CallValuesAsync("interactive", Values(row.GetProperty("input")), output: writer, input: reader);
        });
        Assert.Equal(row.GetProperty("error").GetString(), error?.Message);
        Assert.Equal(row.GetProperty("status").ValueKind == JsonValueKind.Null ? null : (int?)row.GetProperty("status").GetInt32(), status);
        Assert.Equal(row.GetProperty("interactive").ValueKind == JsonValueKind.Null ? null : (bool?)row.GetProperty("interactive").GetBoolean(), trace.Interactive);
        Assert.Equal(row.GetProperty("prompts").GetInt32(), trace.Prompts);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("answer").GetRawText()), JsonSerializer.SerializeToNode(trace.Answer)));
        Assert.Equal(row.GetProperty("inputSame").ValueKind == JsonValueKind.Null ? null : (bool?)row.GetProperty("inputSame").GetBoolean(), trace.InputSame);
        Assert.Equal(row.GetProperty("remaining").GetString(), reader.ReadToEnd());
        Assert.Equal(row.GetProperty("outputEmpty").GetBoolean(), buffer.ToString().Length == 0);
    }
    [Theory, MemberData(nameof(NestedCases))]
    public async Task NestedInputsFollowNativeContextInsteadOfParentOutputSuppression(string reference)
    {
        using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        var trace = new Trace(); using var services = new ServiceCollection().AddSingleton(trace).BuildServiceProvider();
        await using var app = new ConsoleApplication(services) { ShellVerbosity = 0 }; app.Add(new Parent(trace));
        int? status = null;
        var error = await Record.ExceptionAsync(async () => { status = await app.CallValuesAsync("parent", Values(row.GetProperty("parameters"))); });
        Assert.Equal(row.GetProperty("error").GetString(), error?.Message);
        Assert.Equal(row.GetProperty("status").ValueKind == JsonValueKind.Null ? null : (int?)row.GetProperty("status").GetInt32(), status);
        Assert.Equal(row.GetProperty("levels").EnumerateArray().Select(level => level.GetBoolean()), trace.Levels);
        Assert.Equal(row.GetProperty("prompts").GetInt32(), trace.Prompts);
    }
    [Theory, MemberData(nameof(TreeCases))]
    public async Task TreeAncestorInputsAndLeafInteractionMatchNative(string reference)
    {
        using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        var trace = new Trace(); using var services = new ServiceCollection().BuildServiceProvider();
        await using var app = new ConsoleApplication(services) { ShellVerbosity = row.GetProperty("shell").GetInt32() };
        app.Add(new Command("tree")); app.Add(new Probe(trace, "missing", null, "tree:interactive"));
        int? status = null;
        var error = await Record.ExceptionAsync(async () =>
        {
            status = row.GetProperty("kind").GetString() == "line" ? await app.CallAsync(row.GetProperty("input").GetString()!)
                : await app.CallValuesAsync("tree", Values(row.GetProperty("input")));
        });
        Assert.Equal(row.GetProperty("error").GetString(), error?.Message);
        Assert.Equal(row.GetProperty("status").ValueKind == JsonValueKind.Null ? null : (int?)row.GetProperty("status").GetInt32(), status);
        Assert.Equal(row.GetProperty("interactive").ValueKind == JsonValueKind.Null ? null : (bool?)row.GetProperty("interactive").GetBoolean(), trace.Interactive);
        Assert.Equal(row.GetProperty("levels").EnumerateArray().Select(level => level.GetBoolean()), trace.Levels);
        Assert.Equal(row.GetProperty("prompts").GetInt32(), trace.Prompts);
        Assert.Equal(row.GetProperty("inputSame").ValueKind == JsonValueKind.Null ? null : (bool?)row.GetProperty("inputSame").GetBoolean(), trace.InputSame);
    }
    private sealed class Trace { public bool? Interactive; public bool? InputSame; public int Prompts; public object? Answer; public List<bool> Levels { get; } = []; }
    [Fact]
    public async Task InitializationRunsBeforePromptsAndReleasesInvocationStateAfterFailureAndCancellation()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); await using var app = new ConsoleApplication(services) { ShellVerbosity = 0 };
        var command = new Initializing(); app.Add(command);
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => app.CallAsync("initialize").AsTask());
        Assert.Equal("initialization failed", failure.Message); Assert.Equal(new[] { "initialize" }, command.Events); Assert.Null(app.CommandChain);
        command.Behavior = "wait"; command.Events.Clear(); using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var running = app.CallAsync("initialize", cancellationToken: cancellation.Token).AsTask();
        try
        {
            await command.Started.Task.WaitAsync(cancellation.Token); cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
        }
        finally { cancellation.Cancel(); try { await running; } catch (OperationCanceledException) { } }
        Assert.Equal(new[] { "initialize" }, command.Events); Assert.Null(app.CommandChain);
        command.Behavior = "complete"; command.Events.Clear(); Assert.Equal(7, await app.CallAsync("initialize"));
        Assert.Equal(new[] { "initialize", "prompt", "handle" }, command.Events); Assert.Null(app.CommandChain);
        Assert.Same(command.ChainInput, command.Input()); Assert.Equal("foo", command.Input().Input("name")); Assert.Null(command.ArgumentsBefore!["name"]);
    }
    private sealed class Initializing : Command, IPromptsForMissingInput
    {
        public string Behavior = "fail";
        public List<string> Events { get; } = [];
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public CommandInput? ChainInput;
        public Dictionary<string, object?>? ArgumentsBefore;
        protected override string Signature => "initialize {name}";
        protected override async ValueTask InitializeAsync(CancellationToken cancellationToken)
        {
            Events.Add("initialize");
            ChainInput = Application!.CommandChain!.GetInput<Initializing>(); ArgumentsBefore = Arguments();
            if (Behavior == "fail") throw new InvalidOperationException("initialization failed");
            if (Behavior == "wait") { Started.TrySetResult(); await Task.Delay(Timeout.Infinite, cancellationToken); }
        }
        protected override ValueTask<object?> PromptForMissingArgumentAsync(CommandArgumentDefinition argument, CancellationToken cancellationToken) { Events.Add("prompt"); return ValueTask.FromResult<object?>("foo"); }
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) { Events.Add("handle"); return ValueTask.FromResult(7); }
    }
    private sealed class Probe(Trace trace, string mode, string? fallback, string name = "interactive") : Command, IPromptsForMissingInput
    {
        protected override string Signature => name + " {name" + (mode == "missing" ? "" : "?") + "}";
        protected override ValueTask InitializeAsync(CancellationToken cancellationToken)
        {
            trace.Interactive = Input().IsInteractive; trace.Levels.AddRange(Application!.CommandChain!.Inputs.Select(level => level.IsInteractive));
            return ValueTask.CompletedTask;
        }
        protected override ValueTask<object?> PromptForMissingArgumentAsync(CommandArgumentDefinition argument, CancellationToken cancellationToken) { trace.Prompts++; return ValueTask.FromResult<object?>("foo"); }
        protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken)
        {
            trace.InputSame = ReferenceEquals(Application!.CommandChain!.GetInput<Probe>(), Input());
            trace.Answer = mode switch
            {
                "missing" => Argument("name"), "ask" => await AskAsync("Question", fallback),
                "choice" => await ChoiceAsync("Choose", ["yes", "no"], fallback, 1),
                "multiple" => await ChoicesAsync("Choose", ["yes", "no"], fallback, 1), _ => throw new InvalidOperationException(),
            };
            return 7;
        }
    }
    private sealed class Parent(Trace trace) : Command
    {
        protected override string Signature => "parent {--silent-child}";
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken)
        {
            trace.Levels.Add(Input().IsInteractive);
            return Option("silent-child") is true ? CallSilentAsync<Child>() : CallAsync<Child>();
        }
    }
    private sealed class Child(Trace trace) : Command, IPromptsForMissingInput
    {
        protected override string Signature => "child {name}";
        protected override ValueTask InitializeAsync(CancellationToken cancellationToken) { trace.Levels.Add(Input().IsInteractive); return ValueTask.CompletedTask; }
        protected override ValueTask<object?> PromptForMissingArgumentAsync(CommandArgumentDefinition argument, CancellationToken cancellationToken) { trace.Prompts++; return ValueTask.FromResult<object?>("foo"); }
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) => ValueTask.FromResult(9);
    }
}
