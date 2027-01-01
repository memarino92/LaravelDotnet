using LaravelDotnet.Bus;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Failed;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class QueueConnectionServiceTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BusUsesDefaultDatabaseConnectionAndTrackedAfterCommitRegardlessOfRegistrationOrder(bool syncLast)
    {
        using var db = Open(); var services = new ServiceCollection().AddScoped<Recorder>();
        if (!syncLast) services.AddLaravelSyncQueue();
        services.AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec().RegisterJson<Command>("command"), afterCommit: true);
        if (syncLast) services.AddLaravelSyncQueue();
        using var root = services.BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        var manager = provider.GetRequiredService<QueueManager>(); Assert.Same(manager, provider.GetRequiredService<IQueue>()); Assert.False(manager.Connected()); var queue = Assert.IsType<DatabaseQueue>(manager.Connection()); queue.CreateRepository(); Assert.Same(queue, manager.Connection("database")); Assert.Same(queue, provider.GetRequiredKeyedService<IQueue>("database")); Assert.Equal("database", queue.ConnectionName);
        var bus = provider.GetRequiredService<BusDispatcher>(); var transactions = new DatabaseTransactions(db);
        transactions.Transaction(_ => { Assert.Null(bus.Dispatch(new Command { Value = "persisted" })); Assert.Equal(0, queue.TotalSize()); return 0; });
        Assert.Empty(provider.GetRequiredService<Recorder>().Values); var job = Assert.IsType<DatabaseJob>(queue.Pop()); await provider.GetRequiredService<CallQueuedHandler>().CallAsync(job, queue.RestoreCommand(job)); Assert.Equal(new[] { "persisted" }, provider.GetRequiredService<Recorder>().Values); Assert.Equal(0, queue.TotalSize());
        using var second = root.CreateScope(); var secondManager = second.ServiceProvider.GetRequiredService<QueueManager>(); Assert.False(secondManager.Connected()); Assert.NotSame(queue, secondManager.Connection());
    }
    [Fact]
    public void SharedSyncAndDatabaseEventsRecordEachFailureOnlyOnce()
    {
        using var db = Open(); var failures = new DatabaseUuidFailedJobProvider(db); failures.CreateRepository();
        using var root = new ServiceCollection().AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec()).AddLaravelFailedJobs(_ => failures).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var provider = scope.ServiceProvider; var queue = Assert.IsType<DatabaseQueue>(provider.GetRequiredService<QueueManager>().Connection()); queue.CreateRepository(); var sync = provider.GetRequiredService<SyncQueue>();
        queue.PushRaw("{\"uuid\":\"database-failure\"}"); queue.Pop()!.Fail(new InvalidOperationException("database")); Assert.Equal(1, failures.Count());
        Assert.Throws<InvalidOperationException>(() => sync.Push(new FailingCommand())); Assert.Equal(2, failures.Count()); Assert.Equal("database", failures.Find("database-failure")!.Connection);
    }
    [Fact]
    public void CustomBusResolverIsPreservedAndManagerDefaultsAreScoped()
    {
        using var db = Open(); var custom = new RecordingQueue(); var services = new ServiceCollection().AddLaravelBus(options => options.QueueResolver = (_, _) => custom);
        services.AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec().RegisterJson<Command>("command")); services.AddLaravelSyncQueue();
        using var root = services.BuildServiceProvider(validateScopes: true); using var first = root.CreateScope(); using var second = root.CreateScope();
        first.ServiceProvider.GetRequiredService<BusDispatcher>().Dispatch(new Command()); Assert.Equal(1, custom.Count); var manager = first.ServiceProvider.GetRequiredService<QueueManager>(); Assert.False(manager.Connected()); manager.SetDefaultDriver("sync"); Assert.Equal("database", second.ServiceProvider.GetRequiredService<QueueManager>().GetDefaultDriver());
    }
    private static SqliteConnection Open() { var db = new SqliteConnection("Data Source=:memory:"); db.Open(); return db; }
    [Fact]
    public async Task PersistedPendingDispatchContextReleasesUniqueOwnerWhenModelRestorationDeletesTheJob()
    {
        using var db = Open();
        var codec = new RegisteredQueueCommandCodec().Register<MissingUniqueCommand>("missing-unique", _ => System.Text.Json.JsonSerializer.SerializeToElement(1), _ => throw new ModelNotFoundException(typeof(MissingModel)));
        using var root = new ServiceCollection().AddLaravelDatabaseQueue(_ => db, _ => codec).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        var queue = Assert.IsType<DatabaseQueue>(provider.GetRequiredService<QueueManager>().Connection()); queue.CreateRepository(); var command = new MissingUniqueCommand();
        using (var pending = provider.GetRequiredService<BusDispatcher>().Pending(command)) pending.Dispatch();
        var job = Assert.IsType<DatabaseJob>(queue.Pop()); var context = Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(job.Payload["hiddenContext"]); Assert.Equal(command.UniqueLockOwner, context["laravel_unique_job_lock_owner"]);
        await provider.GetRequiredService<CallQueuedHandler>().CallAsync(job, queue.RestoreCommand(job)); Assert.True(job.IsDeleted); Assert.False(job.HasFailed);
        var locks = provider.GetRequiredService<UniqueLock>(); var replacement = new MissingUniqueCommand(); Assert.True(locks.Acquire(replacement)); locks.Release(replacement);
    }
    [Fact]
    public void MultipleDatabaseConnectionsKeepTheirFactoriesAndDefaultSelection()
    {
        using var firstDb = Open(); using var secondDb = Open();
        RegisteredQueueCommandCodec Codec() => new RegisteredQueueCommandCodec().RegisterJson<Command>("command");
        using var root = new ServiceCollection().AddLaravelDatabaseQueue(_ => firstDb, _ => Codec(), name: "primary")
            .AddLaravelDatabaseQueue(_ => secondDb, _ => Codec(), name: "reports", makeDefault: false).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var provider = scope.ServiceProvider; var manager = provider.GetRequiredService<QueueManager>();
        var first = Assert.IsType<DatabaseQueue>(manager.Connection()); var second = Assert.IsType<DatabaseQueue>(manager.Connection("reports")); first.CreateRepository(); second.CreateRepository();
        var bus = provider.GetRequiredService<BusDispatcher>(); bus.Dispatch(new Command()); bus.Dispatch(new Command { Connection = "reports" });
        Assert.Equal("primary", manager.GetDefaultDriver()); Assert.Equal("primary", first.ConnectionName); Assert.Equal("reports", second.ConnectionName); Assert.Equal(1, first.TotalSize()); Assert.Equal(1, second.TotalSize());
    }
    public sealed class Recorder { public List<string> Values { get; } = []; }
    public sealed class Command : IShouldQueue { public string? Connection { get; set; } public string Value { get; set; } = ""; public void Handle(Recorder recorder) => recorder.Values.Add(Value); }
    public sealed class FailingCommand { public void Handle() => throw new InvalidOperationException("sync"); }
    [DeleteWhenMissingModels] public sealed class MissingUniqueCommand : Queueable, IShouldQueue, IShouldBeUnique { public string UniqueId => "missing"; }
    private sealed class MissingModel : Model { }
    private sealed class RecordingQueue : IQueue { public int Count; public object? Push(object command, string? queue = null) { Count++; return null; } public object? Later(object delay, object command, string? queue = null) => Push(command, queue); public void Bulk(IReadOnlyList<object> commands, string? queue = null) { foreach (var command in commands) Push(command, queue); } }
}
