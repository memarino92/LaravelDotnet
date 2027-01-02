using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.ConsoleSupport;
using LaravelDotnet.ConsoleSupport.Attributes;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class CommandChainLifecycleTests
{
    [Fact]
    public async Task NestedLaravelClassCallsPreserveTheOuterNativeChainAndItsIdentity()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-trees.json")));
        var expected = fixture.RootElement.GetProperty("nested"); var state = new State();
        using var services = new ServiceCollection().AddSingleton(state).BuildServiceProvider(); using var application = Application(services, state);
        Assert.Equal(expected.GetProperty("status").GetInt32(), await application.CallAsync("nested leaf"));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetProperty("calls").GetRawText()), JsonSerializer.SerializeToNode(state.Calls)));
        Assert.Equal(expected.GetProperty("identityPreserved").GetBoolean(), state.Chains.All(chain => ReferenceEquals(chain, state.Chains[0])));
        Assert.Equal(expected.GetProperty("chainCleared").GetBoolean(), application.CommandChain is null);
    }

    [Fact]
    public async Task FailedNestedCallsReleaseTheChainAndAllowReuse()
    {
        var state = new State { Throw = true }; using var services = new ServiceCollection().AddSingleton(state).BuildServiceProvider(); using var application = Application(services, state);
        await Assert.ThrowsAsync<InvalidOperationException>(() => application.CallAsync("nested leaf").AsTask()); Assert.Null(application.CommandChain);
        state.Throw = false; Assert.Equal(7, await application.CallAsync("nested leaf")); Assert.Null(application.CommandChain);
        Assert.Equal(new[] { "before", "child", "before", "child", "after" }, state.Calls.Select(value => value.Stage));
        Assert.NotSame(state.Chains[0], state.Chains[2]);
    }

    [Fact]
    public async Task CancellationReleasesTheLiveChainWithoutMutatingSavedSnapshots()
    {
        var state = new State { Block = true }; using var services = new ServiceCollection().AddSingleton(state).BuildServiceProvider(); using var application = Application(services, state);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var running = application.CallAsync("nested leaf", cancellationToken: cancellation.Token).AsTask(); CommandChain? saved = null;
        try
        {
            await state.Started.Task.WaitAsync(cancellation.Token); saved = Assert.IsType<CommandChain>(application.CommandChain);
            Assert.Equal(new[] { "nested", "nested:leaf" }, saved.Commands.Select(command => command.Definition.Name));
        }
        finally { cancellation.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(5))); }
        Assert.Null(application.CommandChain); state.Block = false;
        Assert.Equal(7, await application.CallAsync("nested leaf")); Assert.NotSame(saved, state.Chains.Last());
        Assert.Equal(new[] { "nested", "nested:leaf" }, saved!.Commands.Select(command => command.Definition.Name));
    }

    [Fact]
    public void ChainCopiesItsLevelsAndLooksUpTheNearestAssignableCommand()
    {
        var root = new Root(); var leaf = new Leaf(new State()); var rootInput = new CommandInput(); var leafInput = new CommandInput();
        var levels = new List<CommandChainLevel> { new(root, rootInput), new(leaf, leafInput) }; var chain = new CommandChain(levels); levels.Clear();
        Assert.Equal(2, chain.Levels.Count); Assert.Same(root, chain.GetCommand("nested")); Assert.Same(rootInput, chain.GetInput<Root>());
        Assert.Same(leaf, chain.GetCommand<Command>()); Assert.Same(leafInput, chain.GetInput(typeof(Command)));
        Assert.Null(chain.GetCommand("missing")); Assert.Null(chain.GetInput(typeof(ConsoleApplication)));
    }

    private static ConsoleApplication Application(IServiceProvider services, State state)
    { var application = new ConsoleApplication(services); application.Add(new Root()); application.Add(new Leaf(state)); return application; }
    public sealed class State
    {
        public bool Throw; public bool Block;
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<Call> Calls { get; } = []; public List<CommandChain> Chains { get; } = [];
        public void Capture(string stage, ConsoleApplication application)
        {
            var chain = application.CommandChain ?? throw new InvalidOperationException("Missing live command chain."); Chains.Add(chain);
            Calls.Add(new(stage, chain.Commands.Select(command => command.Definition.Name).ToArray()));
        }
    }
    public sealed record Call([property: System.Text.Json.Serialization.JsonPropertyName("stage")] string Stage, [property: System.Text.Json.Serialization.JsonPropertyName("commands")] string[] Commands);
    [Signature("nested")]
    public sealed class Root : Command
    { protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) => throw new InvalidOperationException("Ancestor must not run."); }
    [Signature("nested:leaf")]
    public sealed class Leaf(State state) : Command
    {
        protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken)
        {
            state.Capture("before", Application!);
            if (state.Block) { state.Started.TrySetResult(); await Task.Delay(Timeout.Infinite, cancellationToken); }
            var status = await CallAsync<Child>(cancellationToken: cancellationToken); state.Capture("after", Application!); return status;
        }
    }
    [Signature("nested-child")]
    public sealed class Child(State state) : Command
    {
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken)
        { state.Capture("child", Application!); if (state.Throw) throw new InvalidOperationException("child failure"); return ValueTask.FromResult(7); }
    }
}
