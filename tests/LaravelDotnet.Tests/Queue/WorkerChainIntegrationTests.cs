using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using LaravelDotnet.Bus;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class WorkerChainIntegrationTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "worker-chains.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) if (!row.TryGetProperty("phase", out var phase) || phase.GetString() != "batches") yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task OriginalWorkerChainAssertionsReplay(string source, string expected)
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var recorder = new Recorder();
        using var root = Services(db, recorder); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository(); var bus = provider.GetRequiredService<BusDispatcher>(); var assertions = new List<object?[]>();
        var first = new Command { Name = "first" }; var second = new Command { Name = "second" }; var third = new Command { Name = "third" };
        var dynamic = source.Contains("CanBePrepended", StringComparison.Ordinal) || source.Contains("CanBeAppended", StringComparison.Ordinal);
        if (source == "testCatchCallbackIsCalledOnFailure")
        {
            provider.GetRequiredService<ChainCatchCallbackRegistry>().Register("chain-failed", consuming => (Action<Exception?>)(_ => consuming.GetRequiredService<Recorder>().CallbackRan = true));
            bus.Chain(new object[] { first, new Command { Name = "failing", Mode = "fail" }, second }).Catch(ChainCatchCallback.Named("chain-failed")).Dispatch();
        }
        else if (dynamic)
        {
            first.Mode = source.Contains("Prepended", StringComparison.Ordinal) ? "prepend" : "append";
            bus.Chain(source.Contains("WithoutExistingChain", StringComparison.Ordinal) ? new object[] { first } : [first, new Command { Name = "existing" }]).Dispatch();
        }
        else if (source.StartsWith("testChainJobsUse", StringComparison.Ordinal))
        {
            using var pending = new PendingDispatch(provider, first); pending.OnQueue("some_queue").OnConnection("sync1");
            if (source != "testChainJobsUseDefaultConfig") pending.AllOnQueue("some_queue").AllOnConnection("sync1");
            if (source != "testChainJobsUseSameConfig") second.OnQueue("another_queue").OnConnection("sync2");
            pending.Chain([second, third]);
        }
        else if (source.Contains("DispatchIf", StringComparison.Ordinal) || source.Contains("DispatchUnless", StringComparison.Ordinal))
        {
            var chain = bus.Chain(new object[] { first, second });
            if (source.Contains("DispatchIf", StringComparison.Ordinal)) chain.DispatchIf(source.EndsWith("True", StringComparison.Ordinal));
            else chain.DispatchUnless(source.EndsWith("True", StringComparison.Ordinal));
        }
        else
        {
            if (source == "testJobsChainedOnExplicitDelete") first.Mode = "delete";
            if (source == "testSecondJobIsNotFiredIfFirstFailed") first.Mode = "fail";
            if (source == "testSecondJobIsNotFiredIfFirstReleased") first.Mode = "release";
            if (source == "testThirdJobIsNotFiredIfSecondFails") second.Mode = "fail";
            var tail = source is "testJobsCanBeChainedOnSuccessWithSeveralJobs" or "testThirdJobIsNotFiredIfSecondFails" ? new object?[] { second, third } : [second];
            if (source == "testChainJobRemovesFalsy") { first.Chain([second, null, "", 0, Array.Empty<object>()]); assertions.Add(["count", first.Chained.Length]); queue.PushCommand(first); }
            else if (source == "testJobsCanBeChainedViaQueue") { first.Chain(tail); queue.PushCommand(first); }
            else if (source is "testJobsCanBeChainedOnSuccessUsingPendingChain" or "testJobsCanBeChainedOnSuccessUsingBusFacade") bus.Chain(new object[] { first, second }).Dispatch();
            else if (source == "testJobsCanBeChainedOnSuccessUsingBusFacadeAsArguments") bus.DispatchChain(first, second);
            else { using var pending = new PendingDispatch(provider, first); pending.Chain(tail); }
        }
        var worker = provider.GetRequiredService<Worker>();
        Assert.Equal(0, await worker.DaemonAsync("database", "default", new WorkerOptions { StopWhenEmpty = true, Sleep = 0, Memory = 0, Timeout = 0, MaxJobs = 10 })); Assert.Equal(WorkerStopReason.QueueEmpty, worker.LastStopReason);
        void Ran(string name) { var ran = recorder.Values.ContainsKey(name); assertions.Add([ran ? "true" : "false", ran]); }
        if (source == "testCatchCallbackIsCalledOnFailure") { Ran("first"); assertions.Add(["true", recorder.CallbackRan]); Ran("second"); }
        else if (dynamic)
        {
            assertions.Add(["notNull", recorder.Values.ContainsKey("added")]);
            if (!source.Contains("WithoutExistingChain", StringComparison.Ordinal))
            {
                assertions.Add(["notNull", recorder.Values.ContainsKey("existing")]); var added = recorder.Order.IndexOf("added"); var existing = recorder.Order.IndexOf("existing"); assertions.Add(["true", first.Mode == "prepend" ? added < existing : added > existing]);
            }
        }
        else if (source.StartsWith("testChainJobsUse", StringComparison.Ordinal))
            foreach (var name in new[] { "first", "second", "third" })
            {
                var value = recorder.Values[name]; foreach (var setting in new[] { value.Queue, value.Connection }) assertions.Add(setting is null ? ["null", true] : ["same", setting]);
            }
        else if (source.StartsWith("testSecondJobIsNotFired", StringComparison.Ordinal)) Ran("second");
        else if (source == "testThirdJobIsNotFiredIfSecondFails") { Ran("first"); Ran("third"); }
        else { Ran("first"); Ran("second"); if (source == "testJobsCanBeChainedOnSuccessWithSeveralJobs") Ran("third"); }
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(assertions)), source);
    }
    [Fact]
    public void FreshRegistriesRestoreNestedChainsAndRoutingWithoutMutatingCapturedState()
    {
        var first = new Command { Name = "first" }; first.AllOnConnection("database").AllOnQueue("imports").WithDelay(TimeSpan.FromSeconds(3));
        var tail = new Command { Name = "tail" }; tail.OnQueue("own"); first.Chain([tail]); var body = Codec().Capture(first).Body;
        Assert.DoesNotContain("laraveldotnet-managed", body); Assert.DoesNotContain("AssemblyQualifiedName", body);
        first.Chain([]); var snapshot = Codec().Decode(body); var restored = Assert.IsType<Command>(snapshot.Restore()); var next = Assert.IsType<Command>(Assert.Single(restored.Chained).Restore());
        Assert.Equal("imports", restored.ChainQueue); Assert.Equal("database", restored.ChainConnection); Assert.Equal(TimeSpan.FromSeconds(3), restored.Delay); Assert.Equal("own", next.Queue);
        next.Name = "changed"; restored.Chained = []; Assert.Equal("tail", Assert.IsType<Command>(Assert.Single(Assert.IsType<Command>(snapshot.Restore()).Chained).Restore()).Name);
    }
    [Fact]
    public void UnknownNestedCommandsFailBeforeAnyBulkInsertAndLegacyBodiesStillRestore()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var codec = Codec(); var queue = new DatabaseQueue(db, codec: codec); queue.CreateRepository(); var head = new Command(); head.Chain([new Unregistered()]);
        Assert.Throws<InvalidOperationException>(() => queue.BulkCommands([new Command(), head])); Assert.Equal(0, queue.TotalSize());
        var legacy = "{\"format\":\"laraveldotnet-command-v1\",\"alias\":\"command\",\"data\":{\"Name\":\"legacy\"}}"; Assert.Equal("legacy", Assert.IsType<Command>(codec.Decode(legacy).Restore()).Name);
        var state = JsonNode.Parse(codec.Capture(new Command()).Body)!; state["queueable"]!["Chained"] = new JsonArray(JsonNode.Parse(legacy.Replace("\"command\"", "\"unknown\"", StringComparison.Ordinal)));
        Assert.Throws<InvalidOperationException>(() => codec.Decode(state.ToJsonString()).Restore());
    }
    [Fact]
    public void FrameworkEnvelopePreservesCustomSchemaPrivateStateAndExplicitOptionFlags()
    {
        RegisteredQueueCommandCodec PrivateCodec() => new RegisteredQueueCommandCodec().Register<PrivateCommand>("private", value => JsonSerializer.SerializeToElement(value.Read()), value => new PrivateCommand(value.GetString()!)).RegisterJson<Command>("command");
        var original = new PrivateCommand("secret"); original.Chain([new Command { Name = "tail" }]); var restored = Assert.IsType<PrivateCommand>(PrivateCodec().Decode(PrivateCodec().Capture(original).Body).Restore());
        Assert.Equal("secret", restored.Read()); Assert.False(restored.Overrides(nameof(Queueable.Delay))); Assert.Single(restored.Chained);
        original.WithDelay(0); restored = Assert.IsType<PrivateCommand>(PrivateCodec().Decode(PrivateCodec().Capture(original).Body).Restore()); Assert.True(restored.Overrides(nameof(Queueable.Delay))); Assert.Equal(0, restored.Delay);
    }
    internal static RegisteredQueueCommandCodec Codec() => new RegisteredQueueCommandCodec().RegisterJson<Command>("command");
    private static ServiceProvider Services(SqliteConnection db, Recorder recorder) => new ServiceCollection().AddSingleton(recorder).AddLaravelQueues(options => { options.ConfigureConnection("sync1", "sync"); options.ConfigureConnection("sync2", "sync"); }).AddLaravelDatabaseQueue(_ => db, _ => Codec()).BuildServiceProvider(validateScopes: true);
    public sealed class Recorder { public bool CallbackRan; public Dictionary<string, (string? Queue, string? Connection)> Values { get; } = []; public List<string> Order { get; } = []; }
    public sealed class Command : Queueable, IShouldQueue, IInteractsWithQueue
    {
        public string Name { get; set; } = ""; public string Mode { get; set; } = ""; [JsonIgnore] public QueueJob? Job { get; set; }
        public void Handle(Recorder recorder)
        {
            recorder.Values[Name] = (Queue, Connection); recorder.Order.Add(Name);
            if (Mode == "delete") this.Delete(); else if (Mode == "fail") this.Fail(); else if (Mode == "release") this.Release(30);
            else if (Mode == "prepend") PrependToChain(new Command { Name = "added" }); else if (Mode == "append") AppendToChain(new Command { Name = "added" });
        }
    }
    private sealed class Unregistered : Queueable, IShouldQueue { }
    private sealed class PrivateCommand(string value) : Queueable, IShouldQueue { public string Read() => value; }
}
