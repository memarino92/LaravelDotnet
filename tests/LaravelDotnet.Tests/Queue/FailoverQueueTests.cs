using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

namespace LaravelDotnet.Tests.Queue;

public class FailoverQueueTests
{
    [Fact]
    public void PushFailsOverOnException()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var first = new RecordingQueue { Error = new InvalidOperationException("error") }; var second = new RecordingQueue();
        var events = new EventDispatcher(); var observed = new List<QueueFailedOver>(); events.Listen<QueueFailedOver>(observed.Add);
        var manager = new QueueManager(services, new QueueManagerOptions().AddConnection("redis", _ => first).AddConnection("sync", _ => second));
        var queue = new FailoverQueue(manager, events, ["redis", "sync"]);
        queue.Push("some-job");
        var failure = Assert.Single(observed); Assert.Equal("redis", failure.ConnectionName); Assert.Equal("some-job", failure.Command); Assert.Equal("error", failure.Exception.Message);
        Reference("test_push_fails_over_on_exception", [["count", observed.Count], ["same", failure.ConnectionName], ["same", failure.Command], ["same", failure.Exception.Message]]);
        Assert.Equal("some-job", Assert.Single(second.Calls).Command);
        queue.Push("another-job"); Assert.Single(observed);
        first.Error = null; queue.Push("recovered-job"); first.Error = new InvalidOperationException("again"); queue.Push("failed-again"); Assert.Equal(2, observed.Count);
    }

    [Fact]
    public void BulkRespectsAttributeAndPropertyDelays()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var target = new RecordingQueue();
        var manager = new QueueManager(services, new QueueManagerOptions().AddConnection("sync", _ => target));
        var queue = new FailoverQueue(manager, new EventDispatcher(), ["sync"]); var attribute = new AttributeJob(); var property = new PropertyJob();
        queue.Bulk([attribute, property, "regular-job"]);
        Assert.Collection(target.Calls,
            call => { Assert.Same(attribute, call.Command); Assert.Equal(15d, call.Delay); Assert.Null(call.Queue); },
            call => { Assert.Same(property, call.Command); Assert.Equal(30, call.Delay); Assert.Null(call.Queue); },
            call => { Assert.Equal("regular-job", call.Command); Assert.Null(call.Delay); Assert.Null(call.Queue); });
        Reference("test_bulk_respects_job_delays", []);
    }

    [Fact]
    public void ScopedConfigurationSubmitsToFallbackButReadsFirstDatabase()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var first = new DatabaseQueue(db); first.CreateRepository();
        first.Push("first-job", "", "emails"); first.Later(3600, "later-job", "", "emails");
        using var services = new ServiceCollection().AddLaravelQueues(options => options
            .AddConnection("primary", _ => first).AddConnection("backup", _ => new RecordingQueue())
            .AddFailoverConnection("failover", "primary", "backup")).BuildServiceProvider(validateScopes: true);
        using var scope = services.CreateScope(); var manager = scope.ServiceProvider.GetRequiredService<QueueManager>();
        var queue = Assert.IsType<FailoverQueue>(manager.Connection("failover")); Assert.Equal("failover", queue.ConnectionName);
        Assert.Equal(2, queue.Size("emails")); Assert.Equal(1, queue.PendingSize("emails")); Assert.Equal(1, queue.DelayedSize("emails")); Assert.Equal(0, queue.ReservedSize("emails"));
        Assert.Equal(2, queue.TotalSize()); Assert.Equal(1, queue.TotalPendingSize()); Assert.Equal(1, queue.TotalDelayedSize()); Assert.Equal(0, queue.TotalReservedSize());
        Assert.Single(queue.PendingJobs("emails")); Assert.Single(queue.DelayedJobs("emails")); Assert.Empty(queue.ReservedJobs("emails"));
        Assert.Single(queue.AllPendingJobs()); Assert.Single(queue.AllDelayedJobs()); Assert.Empty(queue.AllReservedJobs());
        Assert.NotNull(queue.CreationTimeOfOldestPendingJob("emails")); Assert.Null(queue.CreationTimeOfOldestPendingJob("missing"));
        Assert.NotNull(queue.Pop("emails")); Assert.Equal(1, queue.ReservedSize("emails"));
        var raw = "{\"uuid\":\"raw\",\"job\":\"raw-job\"}"; Assert.NotNull(queue.PushRaw(raw, "raw-queue")); Assert.Equal(1, first.Size("raw-queue"));
        // Submit resolution errors also trigger fallback, while reads never do.
        var fallback = new FailoverQueue(manager, scope.ServiceProvider.GetRequiredService<EventDispatcher>(), ["missing", "backup"]);
        Assert.Equal("id", fallback.Later(10, "fallback-job", "emails"));
        var call = Assert.Single(Assert.IsType<RecordingQueue>(manager.Connection("backup")).Calls); Assert.Equal(10, call.Delay); Assert.Equal("emails", call.Queue);
        Assert.Throws<InvalidOperationException>(() => fallback.Size());
    }

    [Fact]
    public void RawFailureIsSilentAndSuccessfulNullStopsFallback()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var second = new RecordingQueue();
        var manager = new QueueManager(services, new QueueManagerOptions().AddConnection("no-raw", _ => second).AddConnection("null", _ => new SyncQueue(services)));
        var events = new EventDispatcher(); var count = 0; events.Listen<QueueFailedOver>(_ => count++);
        var queue = new FailoverQueue(manager, events, ["no-raw", "null"]); Assert.Null(queue.PushRaw("{}")); Assert.Equal(0, count); Assert.Empty(second.Calls);
        Assert.Equal("no-raw", queue.Connections[0]);
    }

    [Fact]
    public void ListenerFailurePropagatesAndStillUpdatesFailureState()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var first = new RecordingQueue { Error = new Exception("driver") }; var backup = new RecordingQueue();
        var manager = new QueueManager(services, new QueueManagerOptions().AddConnection("first", _ => first).AddConnection("backup", _ => backup));
        var events = new EventDispatcher(); var listenerError = new ApplicationException("listener"); events.Listen<QueueFailedOver>(_ => throw listenerError);
        var queue = new FailoverQueue(manager, events, ["first", "backup"]);
        Assert.Same(listenerError, Assert.Throws<ApplicationException>(() => queue.Push("one"))); Assert.Empty(backup.Calls);
        Assert.Equal("id", queue.Push("two")); Assert.Equal("two", Assert.Single(backup.Calls).Command);
    }

    [Fact]
    public void OldestPendingTimestampUsesAvailabilityAndExcludesDelayedAndReservedRows()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var queue = new DatabaseQueue(db, table: "quoted\"queue"); queue.CreateRepository();
        using var command = db.CreateCommand();
        command.CommandText = "INSERT INTO \"quoted\"\"queue\" (queue,payload,attempts,reserved_at,available_at,created_at) VALUES ('default','{}',0,NULL,20,1),('default','{}',0,NULL,10,2),('default','{}',0,1,5,0),('default','{}',0,NULL,9999999999,0),('other','{}',0,NULL,1,0)";
        command.ExecuteNonQuery(); Assert.Equal(10, queue.CreationTimeOfOldestPendingJob()); Assert.Equal(1, queue.CreationTimeOfOldestPendingJob("other"));
    }

    private static void Reference(string source, object?[][] assertions)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "failover-queues.json")));
        Assert.Empty(fixture.RootElement.GetProperty("remainingMethods").EnumerateArray());
        var row = Assert.Single(fixture.RootElement.GetProperty("cases").EnumerateArray(), row => row.GetProperty("source").GetString() == source);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("assertions").GetRawText()), JsonSerializer.SerializeToNode(assertions)));
    }

    [Fact]
    public void LastExceptionIsRethrownAndEmptyConnectionsFail()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var first = new RecordingQueue { Error = new Exception("first") }; var last = new RecordingQueue { Error = new Exception("last") };
        var manager = new QueueManager(services, new QueueManagerOptions().AddConnection("first", _ => first).AddConnection("last", _ => last));
        Assert.Same(last.Error, Assert.Throws<Exception>(() => new FailoverQueue(manager, new EventDispatcher(), ["first", "last"]).Push("job")));
        Assert.Equal("All failover queue connections failed.", Assert.Throws<InvalidOperationException>(() => new FailoverQueue(manager, new EventDispatcher(), []).Push("job")).Message);
    }

    [Delay(15)] private sealed class AttributeJob;
    private sealed class PropertyJob { public int Delay => 30; }
    private sealed class RecordingQueue : IQueue
    {
        public Exception? Error { get; set; }
        public List<(object Command, object? Delay, string? Queue)> Calls { get; } = [];
        public object? Push(object command, string? queue = null) { Calls.Add((command, null, queue)); if (Error is not null) throw Error; return "id"; }
        public object? Later(object delay, object command, string? queue = null) { Calls.Add((command, delay, queue)); if (Error is not null) throw Error; return "id"; }
        public void Bulk(IReadOnlyList<object> commands, string? queue = null) => throw new NotSupportedException();
    }
}
