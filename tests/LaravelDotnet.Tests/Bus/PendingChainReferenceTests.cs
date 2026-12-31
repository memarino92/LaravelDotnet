using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Bus;
using LaravelDotnet.Queue;
using LaravelDotnet.Support;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Bus;

public sealed class PendingChainReferenceTests
{
    private static readonly AsyncLocal<List<string>?> Handled = new();
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "pending-chains.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void PendingChainMatchesNativeLaravel(string source, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement; var queue = new RecordingQueue(); var connections = new List<string?>();
        using var root = new ServiceCollection().AddLaravelBus(options => options.QueueResolver = (_, connection) => { connections.Add(connection); return queue; }).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var services = scope.ServiceProvider; var bus = services.GetRequiredService<BusDispatcher>();
        if (source.StartsWith("test", StringComparison.Ordinal))
        {
            var assertions = new List<object?>();
            void Jobs(object? expected, object? actual)
            {
                if (expected is IEnumerable<object?> sequence) Assert.Equal(sequence, Assert.IsAssignableFrom<IEnumerable<object?>>(actual)); else Assert.Same(expected, actual);
                assertions.Add(new object?[] { "equals", JobValue(actual) });
            }
            void Same(string expected, string? actual) { Assert.Equal(expected, actual); assertions.Add(new object?[] { "same", actual }); }
            switch (source)
            {
                case "testChainCanBeAppended":
                {
                    var chain = bus.Chain(); var first = new Command("j1"); var second = new Command("j2"); var third = new Command("j3"); chain.Append(first).Append(second).Append(third); Jobs(first, chain.Job); Jobs(new object?[] { second, third }, chain.Chain); break;
                }
                case "testChainCanBeAppendedWithInitialJob":
                case "testChainAppendRemovesFalsy":
                {
                    var first = new Command("j1"); var second = new Command("j2"); var third = new Command("j3"); var chain = bus.Chain([first]); chain.Append(source == "testChainAppendRemovesFalsy" ? new object?[] { second, third, null, "", 0, Array.Empty<object>() } : new object?[] { second, third });
                    Jobs(first, chain.Job); Jobs(new object?[] { second, third }, chain.Chain); break;
                }
                case "testChainRemovesFalsy":
                {
                    var first = new Command("JobChainingTestFirstJob"); var second = new Command("JobChainingTestSecondJob"); var chain = bus.Chain([first, second, null, "", 0, Array.Empty<object>()]); Jobs(first, chain.Job); Jobs(new object?[] { second }, chain.Chain); break;
                }
                case "testChainCanBePrepended":
                {
                    var chain = bus.Chain(); var first = new Command("j1"); var second = new Command("j2"); var third = new Command("j3"); chain.Prepend(first).Prepend(second).Prepend(third); Jobs(third, chain.Job); Jobs(new object?[] { second, first }, chain.Chain); break;
                }
                case "testChainCanBePrependedWithInitialJob":
                case "testChainPrependRemovesFalsy":
                {
                    var first = new Command("j4"); var second = new Command("j1"); var third = new Command("j2"); var fourth = new Command("j3"); var chain = bus.Chain([first]); chain.Prepend(source == "testChainPrependRemovesFalsy" ? new object?[] { second, third, fourth, null, "", 0, Array.Empty<object>() } : new object?[] { second, third, fourth });
                    Jobs(second, chain.Job); Jobs(new object?[] { third, fourth, first }, chain.Chain); break;
                }
                case "testChainConditionable":
                {
                    var chain = bus.Chain([]).OnConnection("sync1").When(true, (value, _) => value.OnConnection("sync2")); Same("sync2", chain.Connection);
                    chain = bus.Chain([]).OnConnection("sync1").When(false, (value, _) => value.OnConnection("sync2")); Same("sync1", chain.Connection); break;
                }
                case "testBatchConditionable":
                {
                    var batch = bus.Batch([]).OnConnection("sync1").When(true, (value, _) => value.OnConnection("sync2")); Same("sync2", batch.Connection());
                    batch = bus.Batch([]).OnConnection("sync1").When(false, (value, _) => value.OnConnection("sync2")); Same("sync1", batch.Connection()); break;
                }
                default: throw new InvalidOperationException("Unhandled original chain method.");
            }
            AssertJson(row.GetProperty("assertions"), assertions); return;
        }
        var head = new Command(); var tail = new Command("tail"); PendingChain pending;
        if (source == "dispatch-head-values")
        {
            object first = row.GetProperty("kind").GetString() switch { "class" => typeof(Command), "closure" => (Action)(() => { }), _ => head }; pending = new PendingChain(services, first, [tail], bus);
        }
        else pending = new PendingChain(services, head, [tail], bus);
        var evaluations = 0; object? result;
        switch (source)
        {
            case "dispatch-route-values":
                head.OnQueue(Read(row.GetProperty("own"))).OnConnection(Read(row.GetProperty("own"))); head.ChainQueue = "old-chain"; head.ChainConnection = "old-chain"; head.Chain([new Command("old")]);
                pending.OnQueue(Read(row.GetProperty("setting"))).OnConnection(Read(row.GetProperty("setting"))).Catch((Action<Exception?>)(_ => { })).Catch((Func<string, int>)(value => value.Length)); result = pending.Dispatch(); break;
            case "dispatch-delay-values": head.WithDelay(Read(row.GetProperty("own"))); pending.WithDelay(Read(row.GetProperty("setting"))); result = pending.Dispatch(); break;
            case "dispatch-head-values": result = row.GetProperty("kind").GetString() == "class" ? pending.Dispatch("constructed") : pending.Dispatch(); break;
            case "dispatch-condition-values":
                object? condition = Read(row.GetProperty("condition")); if (condition is string text) condition = (Func<bool>)(() => { evaluations++; return text == "closure-true"; });
                result = row.GetProperty("mode").GetString() == "if" ? pending.DispatchIf(condition) : pending.DispatchUnless(condition); Assert.Equal(row.GetProperty("evaluations").GetInt32(), evaluations); break;
            default: throw new InvalidOperationException("Unhandled native dispatch case.");
        }
        Assert.Equal(row.GetProperty("result").GetString(), result); AssertJson(row.GetProperty("connections"), connections); AssertJson(row.GetProperty("queued"), queue.Calls);
    }
    [Fact]
    public void DispatchChainSupportsArrayArgumentsAndSyncExecutionWithDynamicEdits()
    {
        Handled.Value = []; using var root = new ServiceCollection().AddLaravelSyncQueue().BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var bus = scope.ServiceProvider.GetRequiredService<BusDispatcher>();
        Assert.Equal(0, bus.DispatchChain(new object?[] { new RuntimeCommand("first") { Mode = "prepend" }, new RuntimeCommand("second") { Mode = "append" }, new RuntimeCommand("third") }));
        Assert.Equal(new[] { "first", "prepended", "second", "third", "appended" }, Handled.Value);
        Handled.Value.Clear(); bus.DispatchChain(new RuntimeCommand("argument-1"), new RuntimeCommand("argument-2")); Assert.Equal(new[] { "argument-1", "argument-2" }, Handled.Value);
    }
    [Fact]
    public void FailedAndReleasedHeadsStopTheRemainderAndCatchReceivesTheFailure()
    {
        Handled.Value = []; using var root = new ServiceCollection().AddLaravelSyncQueue().BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var bus = scope.ServiceProvider.GetRequiredService<BusDispatcher>();
        bus.Chain([new RuntimeCommand("failed") { Mode = "fail" }, new RuntimeCommand("not-run")]).Catch((Action<Exception?>)(static error => Handled.Value!.Add("catch:" + error!.Message))).Dispatch();
        Assert.Equal(new[] { "failed", "catch:failure" }, Handled.Value); Handled.Value.Clear();
        bus.Chain([new RuntimeCommand("released") { Mode = "release" }, new RuntimeCommand("not-run")]).Dispatch(); Assert.Equal(new[] { "released" }, Handled.Value);
    }
    [Fact]
    public void HeadTypesAreConstructedOnlyOnDispatchAndConstructorErrorsKeepIdentity()
    {
        using var root = new ServiceCollection().AddLaravelSyncQueue().BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var bus = scope.ServiceProvider.GetRequiredService<BusDispatcher>(); Handled.Value = []; OptionalCommand.Created = 0;
        var pending = new PendingChain(scope.ServiceProvider, typeof(OptionalCommand), [], bus); Assert.Null(pending.DispatchIf(false)); Assert.Equal(0, OptionalCommand.Created); pending.Dispatch(); Assert.Equal(new[] { "optional" }, Handled.Value); Assert.Equal(1, OptionalCommand.Created);
        var failure = new InvalidOperationException("constructor"); ConstructorFailure.Error = failure; Assert.Same(failure, Record.Exception(() => new PendingChain(scope.ServiceProvider, typeof(ConstructorFailure), [], bus).Dispatch()));
    }
    [Fact]
    public void NestedBatchesAndAQueuedDelegateRunThroughThePublicChainBuilder()
    {
        Handled.Value = []; using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var codec = new ManagedBatchOptionsSerializer();
        using var root = new ServiceCollection().AddLaravelBatches().AddLaravelSyncQueue().AddScoped<IBatchRepository>(provider => new SqliteBatchRepository(db, serializer: codec, services: provider)).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        ((SqliteBatchRepository)services.GetRequiredService<IBatchRepository>()).CreateRepository(); var bus = services.GetRequiredService<BusDispatcher>();
        bus.Chain([bus.Batch([new RuntimeCommand("b1"), new RuntimeCommand("b2")]).WithName("Batch 1"), bus.Batch([new RuntimeCommand("c1")]).WithName("Batch 2"), (Action)(static () => Handled.Value!.Add("closure"))]).Dispatch();
        Assert.Equal(new[] { "b1", "b2", "c1", "closure" }, Handled.Value); Assert.All(services.GetRequiredService<IBatchRepository>().Get(), batch => { Assert.True(batch.Finished()); Assert.Equal(0, batch.PendingJobs); });
    }
    [Fact]
    public void RecursivePreparationFiltersNestedArraysAndCollectionsAndWrapsBatches()
    {
        using var root = new ServiceCollection().AddLaravelBus().BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var bus = scope.ServiceProvider.GetRequiredService<BusDispatcher>(); var job = new Command();
        var pending = bus.Chain([job, new object?[] { new Command("nested"), null, 0 }, new Collection(new object?[] { new Command("collection"), false }), bus.Batch([])]);
        Assert.Same(job, pending.Job); Assert.Single(Assert.IsType<object[]>(pending.Chain[0])); Assert.Single(Assert.IsType<Collection>(pending.Chain[1])); Assert.IsType<ChainedBatch>(pending.Chain[2]);
    }
    private static object? JobValue(object? value) => value switch { Command job => new { job = job.Id }, IEnumerable<object?> sequence => sequence.Select(JobValue).ToArray(), _ => value };
    private static object? Read(JsonElement value) => value.ValueKind switch { JsonValueKind.Null => null, JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.String => value.GetString(), JsonValueKind.Number => value.GetInt64(), _ => throw new InvalidOperationException() };
    private static object Shape(object command)
    {
        var job = Assert.IsAssignableFrom<Queueable>(command); return new { id = command is CallQueuedClosure ? "closure" : ((Command)command).Id, queue = job.Queue, connection = job.Connection, chainQueue = job.ChainQueue, chainConnection = job.ChainConnection, delay = job.Delay, chained = job.Chained.Select(snapshot => Shape(snapshot.Restore())).ToArray(), catchCount = job.ChainCatchCallbacks.Length };
    }
    private static void AssertJson(JsonElement expected, object? actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(actual)), "Expected: " + expected + "\nActual: " + JsonSerializer.Serialize(actual));
    private class Command(string id = "first") : Queueable, IShouldQueue { public string Id { get; set; } = id; }
    private sealed class RecordingQueue : IQueue
    {
        public List<object> Calls { get; } = [];
        public object? Push(object command, string? queue = null) { Calls.Add(new { method = "push", queue, delay = (object?)null, job = Shape(command) }); return "queued"; }
        public object? Later(object delay, object command, string? queue = null) { Calls.Add(new { method = "later", queue, delay, job = Shape(command) }); return "queued"; }
        public void Bulk(IReadOnlyList<object> commands, string? queue = null) => throw new NotSupportedException();
    }
    private class RuntimeCommand(string id) : Queueable, IShouldQueue, IInteractsWithQueue, IBatchable
    {
        public string Id { get; } = id; public string Mode { get; set; } = "handle"; public QueueJob? Job { get; set; } public string? BatchId { get; set; } public BatchFake? FakeBatch { get; set; }
        public void Handle() { Handled.Value!.Add(Id); if (Mode == "prepend") PrependToChain(new RuntimeCommand("prepended")); if (Mode == "append") AppendToChain(new RuntimeCommand("appended")); if (Mode == "fail") this.Fail(new InvalidOperationException("failure")); if (Mode == "release") this.Release(5); }
    }
    private sealed class OptionalCommand : RuntimeCommand { public static int Created; public OptionalCommand(string id = "optional") : base(id) { Created++; } }
    private sealed class ConstructorFailure : Queueable { public static Exception? Error; public ConstructorFailure() => throw Error!; }
}
