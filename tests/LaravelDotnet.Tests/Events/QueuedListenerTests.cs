using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using System.Text.Json.Serialization;

namespace LaravelDotnet.Tests.Events;

public class QueuedListenerTests
{
    [Fact]
    public void OriginalOptionalQueueingObservationsReplay()
    {
        var queue = new RecordingQueue();
        using var root = new ServiceCollection().AddTransient<SelectedListener>().AddTransient<SkippedListener>()
            .AddLaravelQueues(options => { options.AddConnection("recording", _ => queue); options.DefaultConnection = "recording"; })
            .AddLaravelEvents(events => { events.Listen<Message, SelectedListener>(); events.Listen<Message, SkippedListener>(); }).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); scope.ServiceProvider.GetRequiredService<EventDispatcher>().DispatchEvent(new Message { Value = 100 });
        var wrappers = queue.Commands.OfType<IQueuedEventListener>().ToArray();
        var selected = wrappers.Where(job => job.ListenerType == typeof(SelectedListener)).ToArray();
        Assert.Single(selected); Assert.Equal(100, Assert.IsType<Message>(selected[0].EventObject).Value);
        var assertions = new object?[][] { ["true", selected.Length > 0], ["count", selected.Length], ["count", queue.Commands.OfType<QueuedEventListener<Message, SelectedListener>>().Count(job => job.Queue == "not-a-real-queue")], ["count", selected.Count(job => ((Message)job.EventObject).Value == 100)], ["count", wrappers.Count(job => job.ListenerType == typeof(SkippedListener))], ["count", wrappers.Count(job => job.ListenerType == typeof(SkippedListener))] };
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-listeners.json")));
        var row = Assert.Single(fixture.RootElement.GetProperty("cases").EnumerateArray(), row => row.GetProperty("source").GetString() == "testListenersCanBeQueuedOptionally"); Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("assertions").GetRawText()), JsonSerializer.SerializeToNode(assertions)));
    }

    public static IEnumerable<object[]> NativeOptionCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-listeners.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) if (row.GetProperty("source").GetString() != "testListenersCanBeQueuedOptionally" && !UniqueQueuedListenerTests.IsReferenceCase(row.GetProperty("source").GetString()!) && !DebouncedQueuedListenerTests.IsReferenceCase(row.GetProperty("source").GetString()!)) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(NativeOptionCases))]
    public void OriginalQueueOptionAssertionsReplay(string source, string json)
    {
        var assertions = new List<object?[]>(); void True(bool value) { Assert.True(value); assertions.Add(["true", true]); }
        switch (source)
        {
            case "testQueuedEventHandlersAreQueued": True(Assert.Single(Observe<SelectedListener>().Queues) is null); break;
            case "testCustomizedQueuedEventHandlersAreQueued": True(Assert.Single(Observe<CustomizedListener>().Queues) == "my_queue"); break;
            case "testQueueIsSetByGetQueue": True(Assert.Single(Observe<QueueMethodListener>().Queues) == "some_other_queue"); break;
            case "testQueueIsSetByGetQueueDynamically": True(Assert.Single(Observe<DynamicQueueListener>(message: new Message { HighPriority = true }).Queues) == "p0"); break;
            case "testQueueIsSetUsingQueueRoutes": True(Assert.Single(Observe<RouteListener>(routes => routes.Set<RouteListener>("event-queue", "event-connection")).Queues) == "event-queue"); break;
            case "testConnectionIsSetUsingForwardedQueue":
                var forwarded = Observe<ForwardedListener>(routes => routes.Forward("reports", "processing", "cloud")); Assert.Equal("cloud", forwarded.ConnectionName); True(Assert.Single(forwarded.Queues) == "reports"); break;
            case "testQueuePropagateRetryUntilAndMaxExceptions": var options = Assert.IsType<QueuedEventListener<Message, OptionsListener>>(Assert.Single(Observe<OptionsListener>().Commands)); True(options.MaxExceptions == 1 && options.RetryUntil is not null); break;
            case "testQueuePropagatesCountCrashesAsExceptions":
                True(Assert.IsType<QueuedEventListener<Message, CrashAttributeListener>>(Assert.Single(Observe<CrashAttributeListener>().Commands)).CountCrashesAsExceptions);
                True(Assert.IsType<QueuedEventListener<Message, CrashPropertyListener>>(Assert.Single(Observe<CrashPropertyListener>().Commands)).CountCrashesAsExceptions);
                True(!Assert.IsType<QueuedEventListener<Message, OptionsListener>>(Assert.Single(Observe<OptionsListener>().Commands)).CountCrashesAsExceptions); break;
            case "testQueuePropagateTries": True(Assert.IsType<QueuedEventListener<Message, OptionsListener>>(Assert.Single(Observe<OptionsListener>().Commands)).Tries == 5); break;
            case "testQueuePropagateMessageGroupProperty": True(Assert.IsType<QueuedEventListener<Message, GroupPropertyListener>>(Assert.Single(Observe<GroupPropertyListener>().Commands)).MessageGroup == "group-property"); break;
            case "testQueuePropagateMessageGroupMethodOverProperty": True(Assert.IsType<QueuedEventListener<Message, GroupMethodListener>>(Assert.Single(Observe<GroupMethodListener>().Commands)).MessageGroup == "group-method"); break;
            case "testDispatchesOnQueueDefinedWithEnum": True(Assert.Single(Observe<EnumQueueListener>().Queues) == "enumerated-queue"); break;
            case "testQueueIsSetByGetConnection": var connection = Observe<ConnectionMethodListener>(); Assert.Equal("some_other_connection", connection.ConnectionName); Assert.Null(Assert.Single(connection.Queues)); Assert.IsType<QueuedEventListener<Message, ConnectionMethodListener>>(Assert.Single(connection.Commands)); break;
            case "testQueueIsSetByGetConnectionDynamically": var dynamicConnection = Observe<DynamicConnectionListener>(message: new Message { HighPriority = true }); Assert.Equal("redis", dynamicConnection.ConnectionName); Assert.Null(Assert.Single(dynamicConnection.Queues)); Assert.IsType<QueuedEventListener<Message, DynamicConnectionListener>>(Assert.Single(dynamicConnection.Commands)); break;
            case "testDelayIsSetByWithDelay": var delayed = Observe<DelayMethodListener>(); Assert.Equal(20, Assert.Single(delayed.Delays)); Assert.Null(Assert.Single(delayed.Queues)); Assert.IsType<QueuedEventListener<Message, DelayMethodListener>>(Assert.Single(delayed.Commands)); break;
            case "testDelayIsSetByWithDelayDynamically": var dynamicDelay = Observe<DynamicDelayListener>(message: new Message { HighPriority = true }); Assert.Equal(60, Assert.Single(dynamicDelay.Delays)); Assert.Null(Assert.Single(dynamicDelay.Queues)); Assert.IsType<QueuedEventListener<Message, DynamicDelayListener>>(Assert.Single(dynamicDelay.Commands)); break;
            default: throw new InvalidOperationException(source);
        }
        using var expected = JsonDocument.Parse(json); Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.RootElement.GetProperty("assertions").GetRawText()), JsonSerializer.SerializeToNode(assertions)));
    }

    private static RecordingQueue Observe<TListener>(Action<QueueRoutes>? configure = null, Message? message = null) where TListener : class, IEventListener<Message>
    {
        var queue = new RecordingQueue(); using var root = new ServiceCollection().AddScoped<TListener>().AddLaravelQueues(options =>
        {
            foreach (var name in new[] { "recording", "my_connection", "event-connection", "cloud", "some_other_connection", "redis" }) options.AddConnection(name, _ => queue);
            options.DefaultConnection = "recording";
        }).AddLaravelEvents(events => events.Listen<Message, TListener>()).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); configure?.Invoke(scope.ServiceProvider.GetRequiredService<QueueRoutes>());
        scope.ServiceProvider.GetRequiredService<EventDispatcher>().DispatchEvent(message ?? new Message()); return queue;
    }

    [Fact]
    public async Task DurableListenerResolvesTheConsumingScopeAndAwaitsItsHandler()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var seen = new List<string>();
        using var root = new ServiceCollection().AddScoped<ScopeIdentity>().AddScoped<ScopedListener>().AddSingleton(seen)
            .AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec().RegisterQueuedListener<Message, ScopedListener>("scoped-listener-v1"))
            .AddLaravelEvents(events => events.Listen<Message, ScopedListener>()).BuildServiceProvider(validateScopes: true);
        string producing;
        using (var producer = root.CreateScope())
        {
            producing = producer.ServiceProvider.GetRequiredService<ScopeIdentity>().Id;
            var queue = (DatabaseQueue)producer.ServiceProvider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository();
            var message = new Message { Value = 100 }; producer.ServiceProvider.GetRequiredService<EventDispatcher>().DispatchEvent(message); message.Value = 200; Assert.Empty(seen);
        }
        using var consumer = root.CreateScope(); var provider = consumer.ServiceProvider;
        var consuming = provider.GetRequiredService<ScopeIdentity>().Id; Assert.NotEqual(producing, consuming);
        var job = Assert.IsType<DatabaseJob>(await provider.GetRequiredService<Worker>().RunNextJobAsync("database", "default", new WorkerOptions { Sleep = 0 }));
        Assert.True(job.IsDeleted); Assert.False(job.HasFailed); Assert.Equal(new[] { consuming + ":100" }, seen);
    }

    [Fact]
    public void QueuedResultsDoNotHaltSubsequentEventListenersAndDeclinedJobsDoNotRunInline()
    {
        using var root = new ServiceCollection().AddTransient<SkippedListener>().AddTransient<SelectedListener>().AddLaravelQueues(options => options.DefaultConnection = "null")
            .AddLaravelEvents(events => { events.Listen<Message, SelectedListener>(); events.Listen<Message, SkippedListener>(); }).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var events = scope.ServiceProvider.GetRequiredService<EventDispatcher>(); var called = false;
        events.Listen<Message>(_ => { called = true; return "following"; }); Assert.Equal("following", events.UntilEvent(new Message())); Assert.True(called);
    }

    [Fact]
    public async Task ConsumingMiddlewareUnwindsBeforeAwaitedFailureCallbacksAndFailureEvents()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var trace = new List<string>();
        using var root = new ServiceCollection().AddSingleton(trace).AddScoped<FailingListener>()
            .AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec().RegisterQueuedListener<Message, FailingListener>("failing-listener-v1"))
            .AddLaravelEvents(events => events.Listen<Message, FailingListener>()).BuildServiceProvider(validateScopes: true);
        using (var producer = root.CreateScope())
        {
            var queue = (DatabaseQueue)producer.ServiceProvider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository();
            producer.ServiceProvider.GetRequiredService<EventDispatcher>().DispatchEvent(new Message { Value = 100 }); Assert.Empty(trace);
        }
        using var consumer = root.CreateScope(); var provider = consumer.ServiceProvider;
        provider.GetRequiredService<EventDispatcher>().Listen<LaravelDotnet.Queue.Events.JobFailed>(_ => trace.Add("event"));
        var job = Assert.IsType<DatabaseJob>(await provider.GetRequiredService<Worker>().RunNextJobAsync("database", "default", new WorkerOptions { Sleep = 0 }));
        Assert.True(job.HasFailed); Assert.True(job.IsDeleted); Assert.Equal(new[] { "before:100", "handle:100", "after", "failed:100:failure", "event" }, trace);
    }

    [Fact]
    public void NamedListenersUseManagedSnapshotsAndExplicitDelegatesRemainInline()
    {
        var seen = new List<string>(); using var root = new ServiceCollection().AddSingleton(seen).AddScoped<NamedListener>().AddScoped<SelectedListener>().AddLaravelQueues()
            .AddLaravelEvents(events => { events.Listen<NamedListener>("named"); events.Listen<Message, SelectedListener>((_, message) => "inline:" + message.Value); }).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var events = scope.ServiceProvider.GetRequiredService<EventDispatcher>(); events.Dispatch("named", "value"); Assert.Equal(new[] { "named:value" }, seen);
        Assert.Equal("inline:100", Assert.Single(events.DispatchEvent(new Message { Value = 100 })));
    }

    [Fact]
    public void ShouldQueueReceivesACloneAndDynamicDelayMethodsOverrideProperties()
    {
        var message = new Message { Value = 100 }; var queued = Observe<MutatingSelectionListener>(message: message);
        var copied = Assert.IsType<Message>(Assert.IsAssignableFrom<IQueuedEventListener>(Assert.Single(queued.Commands)).EventObject);
        Assert.NotSame(message, copied); Assert.Equal(100, message.Value); Assert.Equal(101, copied.Value);
        Assert.Equal(20, Assert.Single(Observe<DelayMethodListener>().Delays)); Assert.Equal(60, Assert.Single(Observe<DynamicDelayListener>(message: new Message { HighPriority = true }).Delays));
    }

    [Fact]
    public void UnsupportedAndConflictingPoliciesFailBeforeSubmitting()
    {
        Assert.Equal("A debounced listener cannot also implement ShouldBeUnique.", Assert.Throws<InvalidOperationException>(() => Observe<UniqueDebouncedListener>()).Message);
        Assert.Equal("key", Assert.IsAssignableFrom<Delegate>(Assert.IsType<QueuedEventListener<Message, DeduplicatedListener>>(Assert.Single(Observe<DeduplicatedListener>().Commands)).Deduplicator).DynamicInvoke("payload", "queue"));
    }

    public sealed class Message { public int Value { get; set; } public bool HighPriority { get; set; } }
    public sealed class SelectedListener : IShouldQueue, IEventListener<Message> { public bool ShouldQueue() => true; public object? Handle(Message message) => throw new InvalidOperationException("A queued listener ran inline."); }
    public sealed class SkippedListener : IShouldQueue, IEventListener<Message> { public bool ShouldQueue(Message message) => false; public object? Handle(Message message) => throw new InvalidOperationException("A skipped listener ran."); }
    public sealed class ScopeIdentity { public string Id { get; } = Guid.NewGuid().ToString("N"); }
    public class CustomizedListener : IShouldQueue, IEventListener<Message> { public string Queue => "my_queue"; public string Connection => "my_connection"; public object? Handle(Message message) => throw new InvalidOperationException(); }
    public sealed class QueueMethodListener : CustomizedListener { public string ViaQueue() => "some_other_queue"; }
    public sealed class DynamicQueueListener : IShouldQueue, IEventListener<Message> { public string ViaQueue(Message message) => message.HighPriority ? "p0" : "p1"; public object? Handle(Message message) => throw new InvalidOperationException(); }
    public sealed class ConnectionMethodListener : IShouldQueue, IEventListener<Message> { public string Connection => "my_connection"; public string ViaConnection() => "some_other_connection"; public object? Handle(Message message) => throw new InvalidOperationException(); }
    public sealed class DynamicConnectionListener : IShouldQueue, IEventListener<Message> { public string? ViaConnection(Message message) => message.HighPriority ? "redis" : null; public object? Handle(Message message) => throw new InvalidOperationException(); }
    public sealed class RouteListener : IShouldQueue, IEventListener<Message> { public object? Handle(Message message) => throw new InvalidOperationException(); }
    public sealed class ForwardedListener : IShouldQueue, IEventListener<Message> { public string Queue => "reports"; public object? Handle(Message message) => throw new InvalidOperationException(); }
    public sealed class OptionsListener : IShouldQueue, IEventListener<Message> { public int MaxExceptions => 1; public DateTimeOffset RetryUntil() => DateTimeOffset.UtcNow.AddHours(1); public int Tries() => 5; public object? Handle(Message message) => throw new InvalidOperationException(); }
    [CountCrashesAsExceptions] public sealed class CrashAttributeListener : IShouldQueue, IEventListener<Message> { public object? Handle(Message message) => throw new InvalidOperationException(); }
    public sealed class CrashPropertyListener : IShouldQueue, IEventListener<Message> { public bool CountCrashesAsExceptions => true; public object? Handle(Message message) => throw new InvalidOperationException(); }
    public class GroupPropertyListener : IShouldQueue, IEventListener<Message> { public string MessageGroup => "group-property"; public object? Handle(Message message) => throw new InvalidOperationException(); }
    public sealed class GroupMethodListener : GroupPropertyListener { public new string MessageGroup(Message message) => "group-method"; }
    private enum QueueName { [JsonStringEnumMemberName("enumerated-queue")] Enumerated }
    public sealed class EnumQueueListener : IShouldQueue, IEventListener<Message> { public object ViaQueue() => QueueName.Enumerated; public object? Handle(Message message) => throw new InvalidOperationException(); }
    public sealed class DelayMethodListener : IShouldQueue, IEventListener<Message> { public int Delay => 10; public int WithDelay() => 20; public object? Handle(Message message) => throw new InvalidOperationException(); }
    public sealed class DynamicDelayListener : IShouldQueue, IEventListener<Message> { public int WithDelay(Message message) => message.HighPriority ? 60 : 15; public object? Handle(Message message) => throw new InvalidOperationException(); }
    public sealed class MutatingSelectionListener : IShouldQueue, IEventListener<Message> { public bool ShouldQueue(Message message) { message.Value++; return true; } public object? Handle(Message message) => throw new InvalidOperationException(); }
    public sealed class NamedListener(List<string> seen) : IShouldQueue, IEventListener<EventContext> { public object? Handle(EventContext message) { seen.Add(message.Name + ":" + message.Payload[0]); return null; } }
    public sealed class UniqueListener : IShouldQueue, IShouldBeUnique, IEventListener<Message> { public object? Handle(Message message) => null; }
    [DebounceFor(5)] public sealed class DebouncedListener : IShouldQueue, IEventListener<Message> { public object? Handle(Message message) => null; }
    [DebounceFor(5)] public sealed class UniqueDebouncedListener : IShouldQueue, IShouldBeUnique, IEventListener<Message> { public object? Handle(Message message) => null; }
    public sealed class DeduplicatedListener : IShouldQueue, IEventListener<Message> { public string DeduplicationId(string payload, string? queue) => "key"; public object? Handle(Message message) => null; }
    public sealed class FailingListener(List<string> trace) : IShouldQueue, IEventListener<Message>, IInteractsWithQueue
    {
        public QueueJob? Job { get; set; }
        public IEnumerable<object?> Middleware(Message message)
        {
            QueueMiddleware middleware = async (command, next) => { trace.Add("before:" + message.Value); try { return await next(command); } finally { trace.Add("after"); } };
            return [middleware];
        }
        public object? Handle(Message message) => HandleAsync(message);
        private async Task HandleAsync(Message message) { Assert.NotNull(Job); trace.Add("handle:" + message.Value); await Task.Yield(); throw new ApplicationException("failure"); }
        public async Task Failed(Message message, Exception? error) { await Task.Yield(); Assert.NotNull(Job); trace.Add("failed:" + message.Value + ":" + error?.Message); }
    }
    public sealed class ScopedListener(ScopeIdentity scope, List<string> seen) : IShouldQueue, IEventListener<Message>, IInteractsWithQueue
    {
        public QueueJob? Job { get; set; }
        public object? Handle(Message message) => HandleAsync(message);
        private async Task HandleAsync(Message message) { await Task.Yield(); Assert.NotNull(Job); seen.Add(scope.Id + ":" + message.Value); }
    }
    private sealed class RecordingQueue : IQueue, IQueueConnection
    {
        public string? ConnectionName { get; set; }
        public List<string?> Queues { get; } = [];
        public List<object?> Delays { get; } = [];
        public List<object> Commands { get; } = [];
        public object? Push(object command, string? queue = null) { Commands.Add(command); Queues.Add(queue); Delays.Add(null); return "queued"; }
        public object? Later(object delay, object command, string? queue = null) { Commands.Add(command); Queues.Add(queue); Delays.Add(delay); return "queued"; }
        public void Bulk(IReadOnlyList<object> commands, string? queue = null) { foreach (var command in commands) Push(command, queue); }
    }
}
