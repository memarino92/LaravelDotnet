using LaravelDotnet.Bus;
using LaravelDotnet.Cache;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Support;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using System.Transactions;

namespace LaravelDotnet.Tests.Events;

public class UniqueQueuedListenerTests
{
    private static readonly HashSet<string> ReferenceNames = ["testQueuePropagatesShouldBeUnique", "testUniqueListenerNotQueuedWhenLockNotAcquired", "testQueuePropagatesShouldBeUniqueUntilProcessing", "testQueuePropagatesUniqueIdFromMethod", "testUniqueLockKeyUsesListenerClassName", "testUniqueLockIsAcquiredWithListenerClassName", "testUniqueViaUsesListenerCacheRepository", "testUniqueLockIsReleasedOnProcessingWithListenerClassName", "testUniqueUntilProcessingLockIsReleasedBeforeHandling"];
    internal static bool IsReferenceCase(string source) => ReferenceNames.Contains(source);
    public static IEnumerable<object[]> NativeCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-listeners.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) if (IsReferenceCase(row.GetProperty("source").GetString()!)) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(NativeCases))]
    public async Task OriginalUniquenessAssertionsReplay(string source, string json)
    {
        var assertions = new List<object?[]>(); void True(bool value) { Assert.True(value); assertions.Add(["true", true]); }
        switch (source)
        {
            case "testQueuePropagatesShouldBeUnique": Reference<ReferenceListener>((queue, _) => { var command = Assert.IsType<QueuedEventListener<Message, ReferenceListener>>(Assert.Single(queue.Commands)); True(command.ShouldBeUnique && !command.ShouldBeUniqueUntilProcessing && command.UniqueId == "unique-listener-id" && command.UniqueFor == 60); }); break;
            case "testUniqueListenerNotQueuedWhenLockNotAcquired":
                Reference<ReferenceListener>((queue, _) => { Assert.Empty(queue.Commands); assertions.Add(["empty", true]); }, before: provider => Assert.True(provider.GetRequiredService<ArrayCacheStore>().Lock(UniqueLock.GetKey(new QueuedEventListener<Message, ReferenceListener> { UniqueId = "unique-listener-id" })).Acquire())); break;
            case "testQueuePropagatesShouldBeUniqueUntilProcessing": Reference<ReferenceUntilListener>((queue, _) => { var command = Assert.IsType<QueuedEventListener<Message, ReferenceUntilListener>>(Assert.Single(queue.Commands)); True(command.ShouldBeUnique && command.ShouldBeUniqueUntilProcessing); }); break;
            case "testQueuePropagatesUniqueIdFromMethod": Reference<MethodIdListener>((queue, _) => True(Assert.IsType<QueuedEventListener<Message, MethodIdListener>>(Assert.Single(queue.Commands)).UniqueId == "unique-id-event-123"), new Message { Id = "event-123" }); break;
            case "testUniqueLockKeyUsesListenerClassName":
                using (var expected = JsonDocument.Parse(json))
                {
                    var nativeName = expected.RootElement.GetProperty("nativeListenerName").GetString()!;
                    Assert.Equal(expected.RootElement.GetProperty("nativeLockKey").GetString(), UniqueLock.GetKey(new NamedCommand(nativeName)));
                    var command = new QueuedEventListener<Message, ReferenceListener> { UniqueId = "test-id" };
                    Assert.Equal(typeof(ReferenceListener).FullName, command.DisplayName()); Assert.Equal("laravel_unique_job:" + Str.Of(command.DisplayName()).Hash("xxh128").Value() + ":test-id", UniqueLock.GetKey(command));
                    assertions.Add(["same", "<listener-type>"]); assertions.Add(["same", "<listener-lock-key>"]);
                }
                break;
            case "testUniqueLockIsAcquiredWithListenerClassName": Reference<ReferenceListener>((queue, provider) => { var command = Assert.IsType<QueuedEventListener<Message, ReferenceListener>>(Assert.Single(queue.Commands)); Assert.True(provider.GetRequiredService<ArrayCacheStore>().RestoreLock(UniqueLock.GetKey(command), command.UniqueLockOwner).IsOwnedByCurrentProcess()); True(queue.Commands.Count > 0); }); break;
            case "testUniqueViaUsesListenerCacheRepository": Reference<CustomCacheListener>((queue, provider) => { var command = Assert.IsType<QueuedEventListener<Message, CustomCacheListener>>(Assert.Single(queue.Commands)); var key = UniqueLock.GetKey(command); Assert.False(provider.GetRequiredService<ArrayCacheStore>().Lock(key).IsLocked()); Assert.True(provider.GetRequiredService<CustomCache>().Repository.Store.RestoreLock(key, command.UniqueLockOwner).IsOwnedByCurrentProcess()); True(queue.Commands.Count > 0); }); break;
            case "testUniqueLockIsReleasedOnProcessingWithListenerClassName": True((await ReleaseOwnerless<ReferenceListener>("unique-listener-id")).Deleted); break;
            case "testUniqueUntilProcessingLockIsReleasedBeforeHandling": var released = await ReleaseOwnerless<ReferenceUntilListener>("until-processing-id"); True(released.Deleted); True(released.Released); break;
            default: throw new InvalidOperationException(source);
        }
        using var fixtureRow = JsonDocument.Parse(json); Assert.True(JsonNode.DeepEquals(JsonNode.Parse(fixtureRow.RootElement.GetProperty("assertions").GetRawText()), JsonSerializer.SerializeToNode(assertions)));
    }

    private static IServiceCollection ReferenceServices<TListener>(RecordingQueue queue) where TListener : class, IEventListener<Message> => new ServiceCollection()
        .AddScoped<TListener>().AddSingleton<Recorder>().AddSingleton(new CustomCache(new CacheRepository(new ArrayCacheStore())))
        .AddLaravelQueues(options => { options.AddConnection("recording", _ => queue); options.DefaultConnection = "recording"; })
        .AddLaravelEvents(events => events.Listen<Message, TListener>());
    private static void Reference<TListener>(Action<RecordingQueue, IServiceProvider> inspect, Message? message = null, Action<IServiceProvider>? before = null) where TListener : class, IEventListener<Message>
    {
        var queue = new RecordingQueue(); using var root = ReferenceServices<TListener>(queue).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        provider.GetRequiredService<CacheStoreRegistry>().Register("custom", provider.GetRequiredService<CustomCache>().Repository);
        before?.Invoke(provider); provider.GetRequiredService<EventDispatcher>().DispatchEvent(message ?? new Message()); inspect(queue, provider);
    }
    private static async Task<(bool Deleted, bool Released)> ReleaseOwnerless<TListener>(string id) where TListener : class, IEventListener<Message>
    {
        using var root = ReferenceServices<TListener>(new RecordingQueue()).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        var command = new QueuedEventListener<Message, TListener> { Event = new Message { Id = id }, UniqueId = id, ShouldBeUnique = true, ShouldBeUniqueUntilProcessing = typeof(IShouldBeUniqueUntilProcessing).IsAssignableFrom(typeof(TListener)) };
        var store = provider.GetRequiredService<ArrayCacheStore>(); var key = UniqueLock.GetKey(command); Assert.True(store.Lock(key).Acquire());
        var job = new FakeJob(); await new CallQueuedHandler(provider).CallAsync(job, new QueueCommandSerializer().Capture(command));
        Assert.False(store.Lock(key).IsLocked()); return (job.IsDeleted, provider.GetRequiredService<Recorder>().ReleasedBeforeHandling);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DuplicateEventsShareAnOwnedListenerKeyAndReleaseAtTheConfiguredBoundary(bool untilProcessing)
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var recorder = new Recorder();
        using var root = new ServiceCollection().AddSingleton(recorder).AddScoped<Listener>().AddScoped<UntilListener>()
            .AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec().RegisterQueuedListener<Message, Listener>("unique-listener").RegisterQueuedListener<Message, UntilListener>("until-listener"))
            .AddLaravelEvents(events => { events.Listen<Message, Listener>(); events.Listen<Message, UntilListener>(); }).BuildServiceProvider(validateScopes: true);
        var sample = untilProcessing ? (Queueable)new QueuedEventListener<Message, UntilListener> { UniqueId = "one" } : new QueuedEventListener<Message, Listener> { UniqueId = "one" };
        var key = UniqueLock.GetKey(sample); var store = root.GetRequiredService<ArrayCacheStore>();
        using (var producer = root.CreateScope())
        {
            var provider = producer.ServiceProvider; var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository();
            var events = provider.GetRequiredService<EventDispatcher>(); events.DispatchEvent(new Message { Id = "one", Until = untilProcessing }); events.DispatchEvent(new Message { Id = "one", Until = untilProcessing });
            var row = Assert.Single(queue.PendingJobs()); var snapshot = queue.CommandCodec.Decode(row.Payload.GetProperty("data").GetProperty("command").GetString()!);
            var command = Assert.IsAssignableFrom<Queueable>(snapshot.Restore()); Assert.NotEmpty(command.UniqueLockOwner); Assert.True(store.RestoreLock(key, command.UniqueLockOwner).IsOwnedByCurrentProcess());
            Assert.Equal(key, row.Payload.GetProperty("hiddenContext").GetProperty("laravel_unique_job_key").GetString()); Assert.Equal(1, queue.Size());
        }
        using var consumer = root.CreateScope(); var consuming = consumer.ServiceProvider; var worker = consuming.GetRequiredService<Worker>();
        var job = Assert.IsType<DatabaseJob>(await worker.RunNextJobAsync("database", "default", new WorkerOptions { Sleep = 0 })); Assert.True(job.IsDeleted); Assert.False(job.HasFailed);
        Assert.Equal(!untilProcessing, recorder.LockWasHeld); Assert.Equal(1, recorder.Calls);
        var available = store.Lock(key); Assert.True(available.Acquire()); Assert.True(available.Release());
        consuming.GetRequiredService<EventDispatcher>().DispatchEvent(new Message { Id = "one", Until = untilProcessing }); Assert.Equal(1, ((DatabaseQueue)consuming.GetRequiredService<QueueManager>().Connection()).Size());
    }

    [Fact]
    public void SubmissionFailureReleasesTheOwnerAndRestoresOuterHiddenContext()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        using var root = new ServiceCollection().AddSingleton(new Recorder()).AddScoped<Listener>()
            .AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec())
            .AddLaravelEvents(events => events.Listen<Message, Listener>()).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var provider = scope.ServiceProvider; var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository();
        var context = provider.GetRequiredService<QueueDispatchContext>(); context.AddHidden("laravel_unique_job_key", "outer");
        Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<EventDispatcher>().DispatchEvent(new Message { Id = "one" }));
        Assert.Equal("outer", context.GetHidden("laravel_unique_job_key")); Assert.Equal(0, queue.Size());
        var key = UniqueLock.GetKey(new QueuedEventListener<Message, Listener> { UniqueId = "one" }); var available = provider.GetRequiredService<ArrayCacheStore>().Lock(key); Assert.True(available.Acquire()); Assert.True(available.Release());
    }

    [Fact]
    public async Task CustomStoreReleasesInTheConsumingScopeAndMissingModelsUseTheRecordedOwner()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var custom = new CustomCache(new CacheRepository(new ArrayCacheStore()));
        using var root = new ServiceCollection().AddSingleton(custom).AddScoped<CustomCacheListener>().AddScoped<MissingListener>()
            .AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec().RegisterQueuedListener<Message, CustomCacheListener>("custom")
                .Register<QueuedEventListener<Message, MissingListener>>("missing", _ => JsonSerializer.SerializeToElement(new { }), _ => throw new ModelNotFoundException(typeof(MissingModel))))
            .AddLaravelEvents(events => { events.Listen<Message, CustomCacheListener>(); events.Listen<Message, MissingListener>(); }).BuildServiceProvider(validateScopes: true);
        root.GetRequiredService<CacheStoreRegistry>().Register("custom", custom.Repository);
        using (var producer = root.CreateScope())
        {
            var provider = producer.ServiceProvider; var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository(); provider.GetRequiredService<EventDispatcher>().DispatchEvent(new Message());
            Assert.Equal(2, queue.Size()); Assert.All(queue.PendingJobs(), row => Assert.Equal("custom", row.Payload.GetProperty("hiddenContext").GetProperty("laravel_unique_job_cache_store").GetString()));
        }
        using var consumer = root.CreateScope(); var worker = consumer.ServiceProvider.GetRequiredService<Worker>();
        for (var index = 0; index < 2; index++) { var job = Assert.IsType<DatabaseJob>(await worker.RunNextJobAsync("database", "default", new WorkerOptions { Sleep = 0 })); Assert.True(job.IsDeleted); Assert.False(job.HasFailed); }
        foreach (var command in new Queueable[] { new QueuedEventListener<Message, CustomCacheListener> { UniqueId = "unique-listener-id" }, new QueuedEventListener<Message, MissingListener> { UniqueId = "missing" } })
        { var available = custom.Repository.Store.Lock(UniqueLock.GetKey(command)); Assert.True(available.Acquire()); Assert.True(available.Release()); }
    }

    [Fact]
    public async Task ExpiredOwnerCannotReleaseAReplacementLease()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var clock = new Clock(); var store = new ArrayCacheStore(clock);
        using var root = new ServiceCollection().AddSingleton(store).AddSingleton<TimeProvider>(clock).AddSingleton<Recorder>().AddScoped<Listener>()
            .AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec().RegisterQueuedListener<Message, Listener>("owner"))
            .AddLaravelEvents(events => events.Listen<Message, Listener>()).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var provider = scope.ServiceProvider; var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository(); provider.GetRequiredService<EventDispatcher>().DispatchEvent(new Message { Id = "one" });
        clock.Now = clock.Now.AddSeconds(61); var replacement = store.Lock(UniqueLock.GetKey(new QueuedEventListener<Message, Listener> { UniqueId = "one" })); Assert.True(replacement.Acquire());
        try { var job = Assert.IsType<DatabaseJob>(await provider.GetRequiredService<Worker>().RunNextJobAsync("database", "default", new WorkerOptions { Sleep = 0 })); Assert.True(job.IsDeleted); Assert.False(job.HasFailed); Assert.True(replacement.IsOwnedByCurrentProcess()); }
        finally { replacement.Release(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RollbackReleasesAnAfterCommitListenerLease(bool databaseDriver)
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var services = new ServiceCollection().AddScoped<CommitListener>();
        if (databaseDriver) services.AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec().RegisterQueuedListener<Message, CommitListener>("commit")); else services.AddLaravelQueues();
        using var root = services.AddLaravelEvents(events => events.Listen<Message, CommitListener>()).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        var queue = provider.GetRequiredService<QueueManager>().Connection(); if (queue is DatabaseQueue database) database.CreateRepository();
        var key = UniqueLock.GetKey(new QueuedEventListener<Message, CommitListener> { UniqueId = "commit" }); var store = provider.GetRequiredService<ArrayCacheStore>();
        using (new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
        { provider.GetRequiredService<EventDispatcher>().DispatchEvent(new Message()); Assert.True(store.Lock(key).IsLocked()); if (queue is DatabaseQueue waiting) Assert.Equal(0, waiting.Size()); }
        var available = store.Lock(key); Assert.True(available.Acquire()); Assert.True(available.Release());
    }

    [Fact]
    public async Task OlderBodiesDoNotGainUniquenessFromTheCurrentListenerType()
    {
        using var root = ReferenceServices<ReferenceListener>(new RecordingQueue()).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        var codec = new RegisteredQueueCommandCodec().RegisterQueuedListener<Message, ReferenceListener>("legacy");
        var body = JsonNode.Parse(codec.Capture(new QueuedEventListener<Message, ReferenceListener> { Event = new Message() }).Body)!;
        foreach (var name in new[] { "ShouldBeUnique", "ShouldBeUniqueUntilProcessing", "UniqueId", "UniqueFor" }) body["data"]!.AsObject().Remove(name);
        var snapshot = codec.Decode(body.ToJsonString()); var command = Assert.IsType<QueuedEventListener<Message, ReferenceListener>>(snapshot.Restore()); Assert.False(command.ShouldBeUnique);
        var lease = provider.GetRequiredService<ArrayCacheStore>().Lock(UniqueLock.GetKey(command)); Assert.True(lease.Acquire());
        try { var job = new FakeJob(); await new CallQueuedHandler(provider).CallAsync(job, snapshot); Assert.True(job.IsDeleted); Assert.True(lease.IsOwnedByCurrentProcess()); }
        finally { lease.Release(); }
    }

    public sealed class Message { public string Id { get; set; } = ""; public bool Until { get; set; } }
    public sealed class Recorder { public bool LockWasHeld; public bool ReleasedBeforeHandling; public int Calls; }
    [UniqueFor(60)] public class Listener(Recorder recorder, ArrayCacheStore store) : IShouldQueue, IShouldBeUnique, IEventListener<Message>
    {
        public bool ShouldQueue(Message message) => message.Until == (this is IShouldBeUniqueUntilProcessing);
        public string UniqueId(Message message) => message.Id;
        public object? Handle(Message message)
        {
            var key = "laravel_unique_job:" + Str.Of(GetType().FullName!).Hash("xxh128").Value() + ":" + message.Id;
            var probe = store.Lock(key); var acquired = probe.Acquire(); recorder.LockWasHeld = !acquired; if (acquired) probe.Release(); recorder.Calls++; return null;
        }
    }
    public sealed class UntilListener(Recorder recorder, ArrayCacheStore store) : Listener(recorder, store), IShouldBeUniqueUntilProcessing;
    public sealed class ReferenceListener : IShouldQueue, IShouldBeUnique, IEventListener<Message> { public string UniqueId => "unique-listener-id"; public int UniqueFor => 60; public object? Handle(Message message) => null; }
    public sealed class ReferenceUntilListener(Recorder recorder, ArrayCacheStore store) : IShouldQueue, IShouldBeUniqueUntilProcessing, IEventListener<Message>
    {
        public object? Handle(Message message) { var key = UniqueLock.GetKey(new QueuedEventListener<Message, ReferenceUntilListener> { UniqueId = message.Id }); var probe = store.Lock(key); recorder.ReleasedBeforeHandling = probe.Acquire(); if (recorder.ReleasedBeforeHandling) probe.Release(); return null; }
    }
    public sealed class MethodIdListener : IShouldQueue, IShouldBeUnique, IEventListener<Message> { public string UniqueId(Message message) => "unique-id-" + message.Id; public object? Handle(Message message) => null; }
    public sealed class CustomCache(CacheRepository repository) { public CacheRepository Repository { get; } = repository; }
    public sealed class CustomCacheListener(CustomCache cache) : IShouldQueue, IShouldBeUnique, IEventListener<Message> { public string UniqueId() => "unique-listener-id"; public int UniqueFor() => 60; public CacheRepository UniqueVia() => cache.Repository; public object? Handle(Message message) => null; }
    [DeleteWhenMissingModels] public sealed class MissingListener(CustomCache cache) : IShouldQueue, IShouldBeUnique, IEventListener<Message> { public string UniqueId => "missing"; public CacheRepository UniqueVia() => cache.Repository; public object? Handle(Message message) => throw new InvalidOperationException("Missing event model was executed."); }
    public sealed class CommitListener : IShouldQueueAfterCommit, IShouldBeUnique, IEventListener<Message> { public string UniqueId => "commit"; public object? Handle(Message message) => throw new InvalidOperationException("A rolled-back listener executed."); }
    public sealed class MissingModel : Model;
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class NamedCommand(string name) { public string DisplayName() => name; public string UniqueId => "test-id"; }
    private sealed class FakeJob : QueueJob;
    private sealed class RecordingQueue : IQueue
    {
        public List<object> Commands { get; } = [];
        public object? Push(object command, string? queue = null) { Commands.Add(command); return null; }
        public object? Later(object delay, object command, string? queue = null) => Push(command, queue);
        public void Bulk(IReadOnlyList<object> commands, string? queue = null) { foreach (var command in commands) Push(command, queue); }
    }
}
