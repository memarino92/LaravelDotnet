using LaravelDotnet.ConsoleSupport;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class CommandLifecycleTests
{
    [Fact]
    public async Task RegisteredLifetimesBelongToScopeAndAutomaticInstancesAreDisposedOnFailure()
    {
        var counts = new Counts();
        using var services = new ServiceCollection().AddSingleton(counts).AddLaravelCommand<RegisteredCommand>().BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using (var scope = services.CreateScope())
        {
            var runner = scope.ServiceProvider.GetRequiredService<CommandRunner>();
            Assert.Equal(3, await runner.RunAsync<RegisteredCommand>([])); Assert.Equal(0, counts.RegisteredDisposed);
            await Assert.ThrowsAsync<InvalidOperationException>(() => runner.RunAsync<AutomaticCommand>([]).AsTask());
            Assert.Equal(1, counts.AutomaticDisposed); Assert.Equal(1, counts.AutomaticRuns);
        }
        Assert.Equal(1, counts.RegisteredDisposed);
    }

    [Fact]
    public async Task SilentNestedCallsPreserveParentOutputAndApplicationStreamOwnership()
    {
        using var services = new ServiceCollection().AddLaravelCommand<WritingCommand>().BuildServiceProvider();
        using var scope = services.CreateScope(); var runner = scope.ServiceProvider.GetRequiredService<CommandRunner>();
        var reader = new OwnedReader("unused"); var writer = new OwnedWriter();
        Assert.Equal(6, await runner.RunAsync(new CallingCommand(), [], writer, reader));
        Assert.Equal("child" + Environment.NewLine + "parent" + Environment.NewLine, writer.ToString());
        Assert.False(reader.Disposed); Assert.False(writer.Disposed);
    }

    [Fact]
    public async Task ConcurrentRunsAreRejectedAndCancellationReleasesTheInstance()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var runner = new CommandRunner(services); var command = new WaitingCommand();
        using var cancellation = new CancellationTokenSource();
        var first = runner.RunAsync(command, ["first"], cancellationToken: cancellation.Token).AsTask();
        await command.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.RunAsync(command, ["second"]).AsTask());
        Assert.Equal("first", command.Argument("value"));
        cancellation.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(17, await runner.RunAsync(command, ["third"]));
        Assert.Equal("third", command.Argument("value"));
        Assert.Throws<InvalidOperationException>(() => command.CallAsync<WritingCommand>());
    }

    [Fact]
    public async Task ChoiceRetriesDefaultsAttemptsAndEofAreBoundedBySuppliedInput()
    {
        var command = new Command(); var output = new OwnedWriter(); command.SetOutput(output); command.SetReader(new StringReader("wrong\n1\n"));
        Assert.Equal("no", await command.ChoiceAsync("Choose", ["yes", "no"])); Assert.Contains("Value \"wrong\" is invalid", output.ToString());
        command.SetReader(new StringReader("\n")); Assert.Equal("yes", await command.ChoiceAsync("Choose", ["yes", "no"], "0"));
        command.SetReader(TextReader.Null); Assert.Equal("no", await command.ChoiceAsync("Choose", ["yes", "no"], "1"));
        Assert.False(command.Input().IsInteractive); Assert.Null(await command.ChoiceAsync("Choose", ["yes", "no"]));
        command.Input().IsInteractive = true;
        var aborted = await Assert.ThrowsAsync<InvalidOperationException>(() => command.ChoiceAsync("Choose", ["yes", "no"]).AsTask()); Assert.Equal("Aborted.", aborted.Message);
        command.Input().IsInteractive = true; command.SetReader(new StringReader("wrong\n")); await Assert.ThrowsAsync<ArgumentException>(() => command.ChoiceAsync("Choose", ["yes", "no"], attempts: 1).AsTask());
        await Assert.ThrowsAsync<ArgumentException>(() => command.ChoiceAsync("Choose", ["yes"], attempts: 0).AsTask());
        await Assert.ThrowsAsync<InvalidOperationException>(() => command.ChoiceAsync("Choose", []).AsTask()); Assert.False(output.Disposed);
    }

    [Fact]
    public async Task PromptUsesTheInvocationsCancellationTokenByDefault()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var runner = new CommandRunner(services); var reader = new WaitingReader();
        using var cancellation = new CancellationTokenSource();
        var pending = runner.RunAsync(new PromptCommand(), [], input: reader, cancellationToken: cancellation.Token).AsTask();
        await reader.Started.Task.WaitAsync(TimeSpan.FromSeconds(5)); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(cancellation.Token, reader.Token);
    }

    [Fact]
    public void MetadataIsBuiltAfterDerivedInitializationAndSnapshotsManualArrayDefaults()
    {
        var command = new InitializedCommand(); Assert.Equal("initialized", command.Name);
        Assert.Equal("ready", command.Definition.Arguments[0].DefaultValue);
        var defaults = new object?[] { "first", 2, false };
        var option = new CommandOptionDefinition("items", acceptsValue: true, array: true, value: defaults);
        defaults[0] = "changed";
        Assert.Equal(new object?[] { "first", 2, false }, Assert.IsAssignableFrom<IEnumerable<object?>>(option.DefaultValue));
        var definition = new CommandSignatureDefinition("sample", [], [option, new("items", acceptsValue: true, array: true, value: new object?[] { "first", 2, false })]);
        Assert.Equal(new object?[] { "first", 2, false }, new LaravelDotnet.Support.Fluent(CommandInputBinder.Bind(definition, []).Options()).Array("items").Values);
        var source = new Dictionary<string, object?> { ["key"] = "original" };
        var argument = new CommandArgumentDefinition("map", value: source); source["key"] = "source-changed";
        var copy = Assert.IsType<Dictionary<string, object?>>(argument.DefaultValue); copy["key"] = "copy-changed";
        Assert.Equal("original", Assert.IsType<Dictionary<string, object?>>(argument.DefaultValue)["key"]);
    }

    public sealed class Counts { public int RegisteredDisposed; public int AutomaticDisposed; public int AutomaticRuns; }
    public sealed class RegisteredCommand(Counts counts) : Command, IDisposable
    {
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) => ValueTask.FromResult(3);
        public void Dispose() => counts.RegisteredDisposed++;
    }
    public sealed class AutomaticCommand(Counts counts) : Command, IAsyncDisposable
    {
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) { counts.AutomaticRuns++; throw new InvalidOperationException("handler failure"); }
        public ValueTask DisposeAsync() { counts.AutomaticDisposed++; return ValueTask.CompletedTask; }
    }
    public sealed class WritingCommand : Command
    { protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) { Info("child"); return ValueTask.FromResult(3); } }
    private sealed class CallingCommand : Command
    {
        protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken)
        { var silent = await CallSilentAsync<WritingCommand>(); var visible = await CallAsync<WritingCommand>(); Info("parent"); return silent + visible; }
    }
    private sealed class WaitingCommand : Command
    {
        private int runs;
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override string Signature => "waiting {value}";
        protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken)
        { if (Interlocked.Increment(ref runs) == 1) { Started.SetResult(); await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken); } return 17; }
    }
    private sealed class PromptCommand : Command
    { protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken) { await ChoiceAsync("Choose", ["yes", "no"]); return 0; } }
    private sealed class WaitingReader : TextReader
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public CancellationToken Token { get; private set; }
        public override async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
        { Token = cancellationToken; Started.SetResult(); await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken); return null; }
    }
    private sealed class OwnedReader(string text) : StringReader(text)
    { public bool Disposed { get; private set; } protected override void Dispose(bool disposing) { Disposed = true; base.Dispose(disposing); } }
    private sealed class OwnedWriter : StringWriter
    { public bool Disposed { get; private set; } protected override void Dispose(bool disposing) { Disposed = true; base.Dispose(disposing); } }
    private sealed class InitializedCommand : Command
    {
        private readonly string name = "initialized";
        private readonly string defaultValue = "ready";
        protected override string CommandName => name;
        protected override IEnumerable<CommandArgumentDefinition> GetArguments() => [new("value", value: defaultValue)];
    }
}
