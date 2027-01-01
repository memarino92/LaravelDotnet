using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Cache;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class QueueProcessingControlsTests
{
    public sealed record NativeCase(JsonElement Fixture) { public override string ToString() => Fixture.GetProperty("operation").GetString() + ":" + Fixture.GetProperty("name").GetString(); }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-processing-controls.json")));
        return document.RootElement.GetProperty("cases").EnumerateArray().Select(row => new object[] { new NativeCase(row.Clone()) }).ToArray();
    }

    [Theory, MemberData(nameof(Cases))]
    public void ReplaysNativeCommandGuardsSignalsAndEvents(NativeCase reference)
    {
        var fixture = reference.Fixture;
        using var services = new ServiceCollection().AddLaravelQueues(options =>
        {
            options.DefaultConnection = "redis"; options.AddConnection("redis", _ => throw new InvalidOperationException("Transport resolution is unnecessary."));
        }).BuildServiceProvider();
        using var scope = services.CreateScope(); var provider = scope.ServiceProvider; var cache = provider.GetRequiredService<CacheStoreRegistry>().Store();
        foreach (var entry in fixture.GetProperty("initial").EnumerateObject()) cache.Put(entry.Name, entry.Value.GetBoolean());
        var keys = fixture.GetProperty("initial").EnumerateObject().Select(entry => entry.Name)
            .Concat(fixture.GetProperty("calls").EnumerateArray().Select(call => call.GetProperty("key").GetString()!)).Distinct().ToArray();
        Dictionary<string, object?> Snapshot() => keys.Where(key => cache.Get(key) is not null).ToDictionary(key => key, key => cache.Get(key));
        var events = new List<object>(); var dispatcher = provider.GetRequiredService<EventDispatcher>();
        void Observe(string type, object data)
        {
            events.Add(new { type, data, signals = Snapshot() });
            if (fixture.GetProperty("name").GetString() == "listener-failure") throw new InvalidOperationException("listener failed");
        }
        dispatcher.Listen<QueuePaused>(value => Observe("QueuePaused", new { connection = value.Connection, queue = value.Queue, ttl = value.Ttl }));
        dispatcher.Listen<QueueResumed>(value => Observe("QueueResumed", new { connection = value.Connection, queue = value.Queue }));
        dispatcher.Listen<QueuesPaused>(_ => Observe("QueuesPaused", new { })); dispatcher.Listen<QueuesResumed>(_ => Observe("QueuesResumed", new { }));
        provider.GetRequiredService<Worker>().Pausable = fixture.GetProperty("enabled").GetBoolean();
        var controls = provider.GetRequiredService<QueueProcessingControls>(); var output = new StringWriter(); int? code = null;
        var queue = fixture.GetProperty("queue").GetString(); var all = fixture.GetProperty("all").GetBoolean();
        var error = Record.Exception(() => code = fixture.GetProperty("operation").GetString() == "pause" ? controls.Pause(queue, all, output) : controls.Resume(queue, all, output));
        if (fixture.GetProperty("error").ValueKind == JsonValueKind.Null) Assert.Null(error);
        else Assert.Equal(fixture.GetProperty("error").GetString(), Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Equal(fixture.GetProperty("exitCode").ValueKind == JsonValueKind.Null ? null : (int?)fixture.GetProperty("exitCode").GetInt32(), code);
        AssertJson(fixture.GetProperty("signals"), Snapshot()); AssertJson(fixture.GetProperty("events"), events);
        var native = fixture.GetProperty("output").GetString()!.Trim(); var prefix = native.IndexOf("  ", StringComparison.Ordinal);
        Assert.Equal(prefix < 0 ? native : native[(prefix + 2)..].Trim(), output.ToString().Trim());
        Assert.False(provider.GetRequiredService<QueueManager>().Connected("redis")); Assert.Same(controls, provider.GetRequiredService<QueueProcessingControls>());
    }

    [Fact]
    public async Task PausedDaemonLeavesRowsForResumedDelivery()
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open();
        using var services = new ServiceCollection().AddScoped<WorkerDaemonTests.Recorder>()
            .AddLaravelDatabaseQueue(_ => database, _ => new RegisteredQueueCommandCodec().RegisterJson<WorkerDaemonTests.Command>("command")).BuildServiceProvider();
        using var scope = services.CreateScope(); var provider = scope.ServiceProvider; var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository();
        queue.BulkCommands([new WorkerDaemonTests.Command(), new WorkerDaemonTests.Command()]);
        var controls = provider.GetRequiredService<QueueProcessingControls>(); var worker = provider.GetRequiredService<Worker>();
        Assert.Equal(0, controls.Pause("database:default"));
        Assert.Equal(0, await worker.DaemonAsync("database", "default", new() { StopWhenEmpty = true, Sleep = 0, Memory = 0 }));
        Assert.Equal(2, queue.Size()); Assert.Empty(provider.GetRequiredService<WorkerDaemonTests.Recorder>().Values);
        Assert.Equal(0, controls.Resume("database:default"));
        Assert.Equal(0, await worker.DaemonAsync("database", "default", new() { StopWhenEmpty = true, Sleep = 0, Memory = 0 }));
        Assert.Equal(0, queue.Size()); Assert.Equal(2, provider.GetRequiredService<WorkerDaemonTests.Recorder>().Values.Count);
    }

    [Fact]
    public void SharedScopesAndGlobalResumePreserveIndividualPauses()
    {
        using var services = new ServiceCollection().AddLaravelQueues().BuildServiceProvider(); using var first = services.CreateScope(); using var second = services.CreateScope();
        var controls = first.ServiceProvider.GetRequiredService<QueueProcessingControls>(); var other = second.ServiceProvider.GetRequiredService<QueueProcessingControls>();
        var manager = second.ServiceProvider.GetRequiredService<QueueManager>();
        Assert.NotSame(controls, other); Assert.Equal(0, controls.Pause("emails")); Assert.Equal(0, controls.Pause(all: true));
        Assert.True(manager.IsPaused("sync", "other")); Assert.Equal(0, other.Resume(all: true));
        Assert.False(manager.IsPaused("sync", "other")); Assert.True(manager.IsPaused("sync", "emails"));
        Assert.Equal(0, other.Resume("emails")); Assert.False(manager.IsPaused("sync", "emails"));
    }

    [Fact]
    public void CancelledControlsDoNotMutateSignalsOrWriteOutput()
    {
        using var services = new ServiceCollection().AddLaravelQueues().BuildServiceProvider(); using var scope = services.CreateScope();
        var controls = scope.ServiceProvider.GetRequiredService<QueueProcessingControls>(); using var cancellation = new CancellationTokenSource(); cancellation.Cancel(); var output = new StringWriter();
        Assert.Throws<OperationCanceledException>(() => controls.Pause(all: true, output: output, cancellationToken: cancellation.Token));
        Assert.Throws<OperationCanceledException>(() => controls.Resume(all: true, output: output, cancellationToken: cancellation.Token));
        Assert.Empty(output.ToString()); Assert.False(scope.ServiceProvider.GetRequiredService<QueueManager>().IsPaused("sync", "emails"));
    }

    private static void AssertJson(JsonElement expected, object actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(actual)));
}
