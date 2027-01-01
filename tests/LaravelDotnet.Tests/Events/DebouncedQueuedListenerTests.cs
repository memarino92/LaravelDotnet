using LaravelDotnet.Bus;
using LaravelDotnet.Cache;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Transactions;

namespace LaravelDotnet.Tests.Events;

public class DebouncedQueuedListenerTests
{
    private static readonly HashSet<string> ReferenceNames = ["testQueuePropagatesDebounceOptions", "testExplicitListenerDelayTakesPrecedenceOverDebounceDelay", "testDebouncedListenerMaxWaitForcesImmediateExecution", "testDebounceViaUsesListenerCacheRepository", "testDebouncedListenerCannotAlsoBeUnique"];
    internal static bool IsReferenceCase(string source) => ReferenceNames.Contains(source);
    public static IEnumerable<object[]> NativeCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-listeners.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) if (IsReferenceCase(row.GetProperty("source").GetString()!)) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(NativeCases))]
    public void OriginalDebounceAssertionsReplay(string source, string json)
    {
        var assertions = new List<object?[]>(); using var db = Open(); var clock = new Clock();
        switch (source)
        {
            case "testQueuePropagatesDebounceOptions":
                using (var root = Services<Listener>(db, clock).BuildServiceProvider(validateScopes: true))
                {
                    using var scope = root.CreateScope(); var provider = scope.ServiceProvider; var queue = Queue(provider); queue.CreateRepository(); provider.GetRequiredService<EventDispatcher>().DispatchEvent(new Message { Id = "event-123" });
                    var command = Restore<Listener>(queue, Assert.Single(queue.DelayedJobs())); var observed = command.DebounceId == "event-123" && command.DebounceOwner.Length > 0 && Equals(provider.GetRequiredService<ArrayCacheStore>().Get(DebounceLock.GetKey(command)), command.DebounceOwner);
                    Assert.True(observed); assertions.Add(["true", observed]); assertions.Add(["same", queue.DelayedSize()]);
                }
                break;
            case "testExplicitListenerDelayTakesPrecedenceOverDebounceDelay":
                using (var root = Services<ExplicitListener>(db, clock).BuildServiceProvider(validateScopes: true))
                {
                    using var scope = root.CreateScope(); var provider = scope.ServiceProvider; var queue = Queue(provider); queue.CreateRepository(); provider.GetRequiredService<EventDispatcher>().DispatchEvent(new Message { Id = "event-123" });
                    var row = Assert.Single(queue.DelayedJobs()); Assert.Equal(20, row.Payload.GetProperty("delay").GetDouble()); var command = Restore<ExplicitListener>(queue, row);
                    Assert.Null(command.Connection); Assert.Null(command.Queue); Assert.NotEmpty(command.DebounceOwner); Assert.Equal(command.DebounceOwner, provider.GetRequiredService<ArrayCacheStore>().Get(DebounceLock.GetKey(command)));
                }
                break;
            case "testDebouncedListenerMaxWaitForcesImmediateExecution":
                using (var root = Services<MaxWaitListener>(db, clock).BuildServiceProvider(validateScopes: true))
                {
                    using var scope = root.CreateScope(); var provider = scope.ServiceProvider; var queue = Queue(provider); queue.CreateRepository(); var events = provider.GetRequiredService<EventDispatcher>();
                    events.DispatchEvent(new Message { Id = "event-123" }); clock.Now = clock.Now.AddSeconds(60); events.DispatchEvent(new Message { Id = "event-123" });
                    Assert.Equal(new[] { 30d, 0d }, queue.AllPendingJobs().OrderBy(row => row.CreatedAt).Select(row => row.Payload.GetProperty("delay").GetDouble()));
                }
                break;
            case "testDebounceViaUsesListenerCacheRepository":
                using (var root = Services<CustomListener>(db, clock).BuildServiceProvider(validateScopes: true))
                {
                    using var scope = root.CreateScope(); var provider = scope.ServiceProvider; var queue = Queue(provider); queue.CreateRepository(); provider.GetRequiredService<EventDispatcher>().DispatchEvent(new Message { Id = "event-123" });
                    var command = Restore<CustomListener>(queue, Assert.Single(queue.DelayedJobs())); var key = DebounceLock.GetKey(command);
                    Assert.Null(provider.GetRequiredService<ArrayCacheStore>().Get(key)); assertions.Add(["null", true]); Assert.Equal(command.DebounceOwner, provider.GetRequiredService<CustomCache>().Repository.Store.Get(key)); assertions.Add(["same", "<debounce-owner>"]);
                }
                break;
            case "testDebouncedListenerCannotAlsoBeUnique":
                using (var root = Services<ConflictingListener>(db, clock).BuildServiceProvider(validateScopes: true))
                {
                    using var scope = root.CreateScope(); var error = Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<EventDispatcher>().DispatchEvent(new Message { Id = "event-123" }));
                    assertions.Add(["exception", "LogicException", error.Message]);
                }
                break;
            default: throw new InvalidOperationException(source);
        }
        using var expected = JsonDocument.Parse(json); Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.RootElement.GetProperty("assertions").GetRawText()), JsonSerializer.SerializeToNode(assertions)));
    }
    [Fact]
    public async Task LaterEventsReplaceOwnersAndOnlyTheLatestStoredEventRuns()
    {
        using var db = Open(); var clock = new Clock(); using var root = Services<Listener>(db, clock).BuildServiceProvider(validateScopes: true);
        using (var producer = root.CreateScope())
        {
            var provider = producer.ServiceProvider; Queue(provider).CreateRepository(); var events = provider.GetRequiredService<EventDispatcher>();
            events.DispatchEvent(new Message { Id = "one", Value = 1 }); clock.Now = clock.Now.AddSeconds(10); events.DispatchEvent(new Message { Id = "one", Value = 2 }); Assert.Equal(2, Queue(provider).DelayedSize());
            var rows = Queue(provider).DelayedJobs(); var first = Restore<Listener>(Queue(provider), rows[0]); var last = Restore<Listener>(Queue(provider), rows[1]); Assert.NotEqual(first.DebounceOwner, last.DebounceOwner);
            Assert.Equal("one", last.DebounceId); Assert.Equal(last.DebounceOwner, provider.GetRequiredService<ArrayCacheStore>().Get(DebounceLock.GetKey(last)));
        }
        clock.Now = clock.Now.AddSeconds(30); using var consumer = root.CreateScope(); var consuming = consumer.ServiceProvider; var debounced = 0;
        consuming.GetRequiredService<EventDispatcher>().Listen<LaravelDotnet.Queue.Events.JobDebounced>(_ => { debounced++; });
        await RunTwo(consuming); Assert.Equal(new[] { 2 }, root.GetRequiredService<Recorder>().Values); Assert.Equal(1, debounced);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 20)]
    public void MaximumWaitUsesImmediateDispatchUnlessAnExplicitDelayWasSelected(bool explicitDelay, int expectedDelay)
    {
        using var db = Open(); var clock = new Clock(); using var root = Services<MaxWaitListener>(db, clock).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        var queue = Queue(provider); queue.CreateRepository(); var events = provider.GetRequiredService<EventDispatcher>();
        events.DispatchEvent(new Message { Id = "one", Value = 1, ExplicitDelay = explicitDelay ? 20 : null }); clock.Now = clock.Now.AddSeconds(60);
        events.DispatchEvent(new Message { Id = "one", Value = 2, ExplicitDelay = explicitDelay ? 20 : null });
        var row = Assert.Single(queue.AllPendingJobs().Concat(queue.AllDelayedJobs()), item => item.CreatedAt == clock.Now); Assert.Equal(expectedDelay, row.Payload.GetProperty("delay").GetDouble());
        Assert.False(string.IsNullOrEmpty(Restore<MaxWaitListener>(queue, row).DebounceOwner));
    }

    [Fact]
    public async Task EventAwareCustomStoreSelectionSurvivesProducerScopeDisposal()
    {
        using var db = Open(); var clock = new Clock(); using var root = Services<CustomListener>(db, clock).BuildServiceProvider(validateScopes: true); string key;
        using (var producer = root.CreateScope())
        {
            var provider = producer.ServiceProvider; var queue = Queue(provider); queue.CreateRepository(); var events = provider.GetRequiredService<EventDispatcher>();
            events.DispatchEvent(new Message { Id = "one", Value = 1 }); events.DispatchEvent(new Message { Id = "one", Value = 2 });
            var last = Restore<CustomListener>(queue, queue.DelayedJobs()[1]); key = DebounceLock.GetKey(last);
            Assert.Null(provider.GetRequiredService<ArrayCacheStore>().Get(key)); Assert.Equal(last.DebounceOwner, provider.GetRequiredService<CustomCache>().Repository.Store.Get(key));
        }
        clock.Now = clock.Now.AddSeconds(30); using var consumer = root.CreateScope(); await RunTwo(consumer.ServiceProvider);
        Assert.Equal(new[] { 2 }, root.GetRequiredService<Recorder>().Values); Assert.Null(root.GetRequiredService<ArrayCacheStore>().Get(key));
    }

    [Fact]
    public async Task EvictedOwnershipFailsOpenLikeTheNativeHandler()
    {
        using var db = Open(); var clock = new Clock(); using var root = Services<Listener>(db, clock).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        var queue = Queue(provider); queue.CreateRepository(); var events = provider.GetRequiredService<EventDispatcher>(); events.DispatchEvent(new Message { Id = "one", Value = 1 }); events.DispatchEvent(new Message { Id = "one", Value = 2 });
        var key = DebounceLock.GetKey(Restore<Listener>(queue, queue.DelayedJobs()[1])); provider.GetRequiredService<ArrayCacheStore>().Forget(key); clock.Now = clock.Now.AddSeconds(30);
        await RunTwo(provider); Assert.Equal(new[] { 1, 2 }, root.GetRequiredService<Recorder>().Values);
    }

    [Fact]
    public async Task RollingBackAnOlderDeferredEventPreservesTheNewerOwner()
    {
        using var db = Open(); var clock = new Clock(); using var root = Services<CommitListener>(db, clock).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        var queue = Queue(provider); queue.CreateRepository(); var events = provider.GetRequiredService<EventDispatcher>(); string owner;
        using (new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
        {
            events.DispatchEvent(new Message { Id = "one", Value = 1 }); Assert.Equal(0, queue.Size());
            using (new TransactionScope(TransactionScopeOption.Suppress, TransactionScopeAsyncFlowOption.Enabled)) events.DispatchEvent(new Message { Id = "one", Value = 2 });
            owner = Restore<CommitListener>(queue, Assert.Single(queue.DelayedJobs())).DebounceOwner;
        }
        var row = Assert.Single(queue.DelayedJobs()); var command = Restore<CommitListener>(queue, row); Assert.Equal(owner, provider.GetRequiredService<ArrayCacheStore>().Get(DebounceLock.GetKey(command)));
        clock.Now = clock.Now.AddSeconds(30); var job = Assert.IsType<DatabaseJob>(await provider.GetRequiredService<Worker>().RunNextJobAsync("database", "default", new WorkerOptions { Sleep = 0 })); Assert.True(job.IsDeleted); Assert.False(job.HasFailed); Assert.Equal(new[] { 2 }, root.GetRequiredService<Recorder>().Values);
    }

    private static IServiceCollection Services<TListener>(SqliteConnection db, Clock clock) where TListener : class, IEventListener<Message> => new ServiceCollection()
        .AddSingleton<TimeProvider>(clock).AddSingleton(new ArrayCacheStore(clock)).AddSingleton(new CustomCache(new CacheRepository(new ArrayCacheStore(clock))))
        .AddSingleton<Recorder>().AddScoped<TListener>().AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec().RegisterQueuedListener<Message, TListener>("listener"))
        .AddLaravelEvents(events => events.Listen<Message, TListener>());
    private static DatabaseQueue Queue(IServiceProvider provider) => (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection();
    private static QueuedEventListener<Message, TListener> Restore<TListener>(DatabaseQueue queue, InspectedJob row) where TListener : class, IEventListener<Message> => Assert.IsType<QueuedEventListener<Message, TListener>>(queue.CommandCodec.Decode(row.Payload.GetProperty("data").GetProperty("command").GetString()!).Restore());
    private static async Task RunTwo(IServiceProvider provider)
    {
        var worker = provider.GetRequiredService<Worker>();
        for (var index = 0; index < 2; index++) { var job = Assert.IsType<DatabaseJob>(await worker.RunNextJobAsync("database", "default", new WorkerOptions { Sleep = 0 })); Assert.True(job.IsDeleted); Assert.False(job.HasFailed); }
        Assert.Equal(0, Queue(provider).Size());
    }
    private static SqliteConnection Open() { var db = new SqliteConnection("Data Source=:memory:"); db.Open(); return db; }
    public sealed class Message { public string Id { get; set; } = ""; public int Value { get; set; } public int? ExplicitDelay { get; set; } }
    public sealed class Recorder { public List<int> Values { get; } = []; }
    [DebounceFor(30)] public sealed class Listener(Recorder recorder) : IShouldQueue, IEventListener<Message> { public string DebounceId(Message message) => message.Id; public object? Handle(Message message) { recorder.Values.Add(message.Value); return null; } }
    [DebounceFor(30)] public sealed class ExplicitListener : IShouldQueue, IEventListener<Message> { public string DebounceId => "event-123"; public int WithDelay() => 20; public object? Handle(Message message) => null; }
    [DebounceFor(30)] public sealed class ConflictingListener : IShouldQueue, IShouldBeUnique, IEventListener<Message> { public object? Handle(Message message) => null; }
    [DebounceFor(30)] public sealed class CommitListener(Recorder recorder) : IShouldQueueAfterCommit, IEventListener<Message> { public string DebounceId(Message message) => message.Id; public object? Handle(Message message) { recorder.Values.Add(message.Value); return null; } }
    [DebounceFor(30, maxWait: 60)] public sealed class MaxWaitListener : IShouldQueue, IEventListener<Message> { public string DebounceId(Message message) => message.Id; public object? WithDelay(Message message) => message.ExplicitDelay; public object? Handle(Message message) => null; }
    public sealed class CustomCache(CacheRepository repository) { public CacheRepository Repository { get; } = repository; }
    [DebounceFor(30)] public sealed class CustomListener(Recorder recorder, CustomCache cache) : IShouldQueue, IEventListener<Message> { public string DebounceId(Message message) => message.Id; public CacheRepository DebounceVia(Message message) { Assert.False(string.IsNullOrEmpty(message.Id)); return cache.Repository; } public object? Handle(Message message) { recorder.Values.Add(message.Value); return null; } }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
}
