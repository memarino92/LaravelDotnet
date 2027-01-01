using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Bus;
using LaravelDotnet.Database;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class DatabaseQueueForwardingTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "database-queue-forwarding.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetProperty("values").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void NativeDatabaseForwardingObservationsReplay(string source, string expected)
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open(); var routes = new QueueRoutes();
        using var services = new ServiceCollection().AddSingleton(routes).BuildServiceProvider(); var events = new EventDispatcher(); var manager = new QueueManager(services, events: events);
        var queue = new DatabaseQueue(database, clock: new Clock(), services: services, events: events, dispatchAfterCommit: source == "after-commit-routing") { ConnectionName = "database" }; queue.CreateRepository();
        string[] StoredQueues() => queue.GetTable().OrderBy("id").Get(database).Select(row => (string)row["queue"]!).ToArray();
        object actual;
        switch (source)
        {
            case "resolution":
                manager.Forward(new Dictionary<string, object?> { ["default"] = "default-target", ["source"] = "destination" }, "database"); manager.Forward("first", "second"); manager.Forward("second", "third"); manager.Forward("connection-only", null, "database");
                var names = new string?[] { null, "", "0", "source", "first", "connection-only", "unchanged" }.Select(queue.GetQueue).ToList();
                queue.ConnectionName = "other"; names.Add(queue.GetQueue("source")); names.Add(queue.GetQueue("first")); actual = names; break;
            case "storage-and-inspection":
            case "reserve-release-clear":
                manager.Forward("source", "destination", "database"); Seed(queue);
                if (source == "storage-and-inspection") actual = new { queues = StoredQueues(), size = queue.Size("source"), pending = queue.PendingSize("source"), delayed = queue.DelayedSize("source"), reserved = queue.ReservedSize("source"), pendingQueues = queue.PendingJobs("source").Select(job => job.Queue).ToArray(), delayedQueues = queue.DelayedJobs("source").Select(job => job.Queue).ToArray() };
                else
                {
                    var job = Assert.IsType<DatabaseJob>(queue.Pop("source")); var reserved = queue.ReservedSize("source"); job.Release(0);
                    var retry = Assert.IsType<DatabaseJob>(queue.Pop("source")); var cleared = queue.Clear("source");
                    actual = new { queue = job.Queue, attempts = job.Attempts, reserved, retryQueue = retry.Queue, cleared, remaining = queue.TotalSize() };
                }
                break;
            case "single-hop-and-bulk-payload":
                manager.Forward("first", "second"); manager.Forward("second", "third"); var hooks = new List<string?>();
                DatabaseQueue.CreatePayloadUsing((_, name, _) => { hooks.Add(name); return new Dictionary<string, object?>(); });
                try { queue.Push("handler", "", "first"); queue.Bulk(["handler"], "", "first"); }
                finally { DatabaseQueue.CreatePayloadUsing(null); }
                actual = new { queues = StoredQueues(), payloadQueues = hooks }; break;
            case "chained-reservation":
                manager.Forward("first", "second"); manager.Forward("second", "third"); queue.PushRaw("{\"job\":\"handler\",\"data\":\"\"}", "first"); queue.PushRaw("{\"job\":\"handler\",\"data\":\"\"}", "second");
                var chained = Assert.IsType<DatabaseJob>(queue.Pop("first"));
                actual = new { jobQueue = chained.Queue, recordQueue = chained.Record.Queue, remainingPending = queue.PendingSize("first") }; break;
            case "release-applies-current-route":
                manager.Forward("first", "second"); queue.PushRaw("{\"job\":\"handler\",\"data\":\"\"}", "first"); var released = Assert.IsType<DatabaseJob>(queue.Pop("first")); manager.Forward("second", "third"); released.Release(0);
                actual = new { queues = StoredQueues(), sourceSize = queue.Size("first"), destinationSize = queue.Size("second") }; break;
            case "after-commit-routing":
                manager.Forward("source", "before"); var payloadQueues = new List<string?>(); var eventQueues = new List<string?>(); events.Listen<JobQueueing>(value => eventQueues.Add(value.Queue));
                DatabaseQueue.CreatePayloadUsing((_, name, _) => { payloadQueues.Add(name); return new Dictionary<string, object?>(); });
                long before;
                try { before = new DatabaseTransactions(database).Transaction(_ => { queue.Push("handler", "", "source"); queue.Bulk(["handler"], "", "source"); var count = queue.TotalSize(); manager.Forward("source", "after"); return count; }); }
                finally { DatabaseQueue.CreatePayloadUsing(null); }
                actual = new { before, queues = StoredQueues(), payloadQueues, eventQueues }; break;
            default: throw new InvalidOperationException(source);
        }
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(actual)), source);
    }

    [Fact]
    public async Task ManagerRoutesShareTheBusRegistryAndForwardedDatabaseJobsExecute()
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open(); var observed = new List<string>();
        using var root = new ServiceCollection().AddSingleton(observed).AddLaravelDatabaseQueue(_ => database, _ => new RegisteredQueueCommandCodec().RegisterJson<Command>("command")).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var provider = scope.ServiceProvider; var manager = provider.GetRequiredService<QueueManager>();
        manager.Route<Command>("source", "database"); manager.Forward("source", "destination", "database"); Assert.False(manager.Connected());
        var queue = Assert.IsType<DatabaseQueue>(manager.Connection()); queue.CreateRepository(); provider.GetRequiredService<BusDispatcher>().Dispatch(new Command());
        Assert.Equal("destination", Assert.Single(queue.AllPendingJobs()).Queue);
        var job = await provider.GetRequiredService<Worker>().RunNextJobAsync("database", "source", new WorkerOptions { Sleep = 0 });
        Assert.NotNull(job); Assert.True(job.IsDeleted); Assert.False(job.HasFailed); Assert.Equal(["handled"], observed); Assert.Equal(0, queue.TotalSize());
    }

    private static void Seed(DatabaseQueue queue)
    {
        queue.Push("handler", "", "source"); queue.Later(60, "handler", "", "source"); queue.PushRaw("{\"job\":\"handler\",\"data\":\"\"}", "source"); queue.Bulk(["handler", "handler"], "", "source");
    }
    public sealed class Command : IShouldQueue { public void Handle(List<string> observed) => observed.Add("handled"); }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero); }
}
