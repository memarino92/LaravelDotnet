using System.Text.Json;
using LaravelDotnet.Bus;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class DurableChainCallbackTests
{
    [Fact]
    public async Task FreshRegistryResolvesAsyncCallbackInTheConsumingScopeBeforeFailedHandler()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        var queue = new DatabaseQueue(db, codec: Codec()); queue.CreateRepository(); var command = new FailingCommand(); command.ChainCatchCallbacks = [ChainCatchCallback.Named("notify")]; queue.PushCommand(command);
        var observed = new List<Guid>();
        var registry = new ChainCatchCallbackRegistry().Register("notify", services => (Func<Exception?, Task>)(async error => { await Task.Delay(1).ConfigureAwait(false); Assert.Equal("failed", error!.Message); var marker = services.GetRequiredService<ScopeMarker>(); marker.Caught = true; observed.Add(marker.Id); }));
        using var root = Services(db, registry);
        for (var index = 0; index < 2; index++)
        {
            using var scope = root.CreateScope(); var provider = scope.ServiceProvider; var marker = provider.GetRequiredService<ScopeMarker>();
            if (index > 0) ((DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection()).PushCommand(command);
            FailingCommand.OnFailed.Value = () => { Assert.True(marker.Caught); marker.Failed = true; };
            try
            {
                var job = await provider.GetRequiredService<Worker>().RunNextJobAsync("database", "default", new WorkerOptions { Sleep = 0 });
                Assert.True(job!.HasFailed); Assert.True(marker.Caught); Assert.True(marker.Failed); Assert.Equal(marker.Id, observed[index]);
            }
            finally { FailingCommand.OnFailed.Value = null; }
        }
        Assert.NotEqual(observed[0], observed[1]); Assert.Equal(0, queue.TotalSize());
    }
    [Fact]
    public void UnnamedCallbacksNeedCustomSchemasAndMissingNamesRemainExplicit()
    {
        var command = new FailingCommand { ChainCatchCallbacks = [(Action)(() => { })] }; Assert.Throws<InvalidOperationException>(() => Codec().Capture(command));
        var called = false;
        RegisteredQueueCommandCodec Custom() => new RegisteredQueueCommandCodec().Register<FailingCommand>("explicit", _ => JsonSerializer.SerializeToElement("known-callback"), value => value.GetString() == "known-callback" ? new FailingCommand { ChainCatchCallbacks = [(Action)(() => called = true)] } : throw new InvalidDataException());
        var restored = Assert.IsType<FailingCommand>(Custom().Decode(Custom().Capture(command).Body).Restore()); restored.InvokeChainCatchCallbacks(null); Assert.True(called);
        command.ChainCatchCallbacks = [ChainCatchCallback.Named("missing")]; restored = Assert.IsType<FailingCommand>(Codec().Decode(Codec().Capture(command).Body).Restore());
        using var services = new ServiceCollection().AddLaravelBus().BuildServiceProvider(); using var scope = services.CreateScope();
        Assert.Throws<KeyNotFoundException>(() => restored.InvokeChainCatchCallbacks(null, scope.ServiceProvider)); Assert.Throws<InvalidOperationException>(() => restored.InvokeChainCatchCallbacks(null));
    }
    [Fact]
    public void CustomCallbackRegistryIsPreservedAndCallbacksPropagateFailures()
    {
        var registry = new CustomRegistry(); using var services = new ServiceCollection().AddSingleton<IChainCatchCallbackRegistry>(registry).AddLaravelBus().BuildServiceProvider();
        Assert.Same(registry, services.GetRequiredService<IChainCatchCallbackRegistry>());
        var command = new FailingCommand { ChainCatchCallbacks = [ChainCatchCallback.Named("throws")] }; var error = Assert.Throws<InvalidOperationException>(() => command.InvokeChainCatchCallbacks(null, services)); Assert.Equal("callback", error.Message); Assert.Equal(new[] { "throws" }, registry.Names);
        var multicast = ChainCatchCallback.Named("one") + ChainCatchCallback.Named("two"); command.ChainCatchCallbacks = [multicast]; Assert.Throws<InvalidOperationException>(() => Codec().Capture(command));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChainedBatchForwardsNamedCallbacksWithItsConsumingScope(bool allowFailures)
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); using var serializer = new ManagedBatchOptionsSerializer(); var reports = new Reports(); var observed = new List<Guid>();
        var registry = new ChainCatchCallbackRegistry().Register("batch-failure", provider => (Action<Exception?>)(error => { Assert.Equal("batch-failure", error!.Message); observed.Add(provider.GetRequiredService<ScopeMarker>().Id); }));
        using var root = new ServiceCollection().AddSingleton<IChainCatchCallbackRegistry>(registry).AddSingleton<IQueueExceptionReporter>(reports).AddScoped<ScopeMarker>().AddLaravelBatches().AddLaravelSyncQueue().AddScoped<IBatchRepository>(provider => new SqliteBatchRepository(db, serializer: serializer, services: provider)).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider; ((SqliteBatchRepository)services.GetRequiredService<IBatchRepository>()).CreateRepository(); var bus = services.GetRequiredService<BusDispatcher>(); var marker = services.GetRequiredService<ScopeMarker>();
        bus.Chain(new object[] { bus.Batch(new object[] { new BatchFailureCommand() }).AllowFailures(allowFailures), new TailCommand() }).Catch(ChainCatchCallback.Named("batch-failure")).Dispatch();
        if (allowFailures) Assert.Empty(observed); else Assert.Equal(new[] { marker.Id }, observed);
        Assert.Equal(allowFailures, marker.Tail); Assert.Empty(reports.Errors);
    }
    private sealed class Reports : IQueueExceptionReporter { public List<Exception> Errors = []; public void Report(Exception error) => Errors.Add(error); }
    public sealed class BatchFailureCommand : Queueable, IShouldQueue, IBatchable, IInteractsWithQueue
    {
        public string? BatchId { get; set; } public BatchFake? FakeBatch { get; set; } public QueueJob? Job { get; set; }
        public void Handle() => this.Fail(new InvalidOperationException("batch-failure"));
    }
    public sealed class TailCommand : Queueable, IShouldQueue { public void Handle(ScopeMarker marker) => marker.Tail = true; }
    private static RegisteredQueueCommandCodec Codec() => new RegisteredQueueCommandCodec().RegisterJson<FailingCommand>("failing");
    private static ServiceProvider Services(SqliteConnection db, ChainCatchCallbackRegistry registry) => new ServiceCollection().AddSingleton<IChainCatchCallbackRegistry>(registry).AddScoped<ScopeMarker>().AddLaravelDatabaseQueue(_ => db, _ => Codec()).BuildServiceProvider(validateScopes: true);
    public sealed class ScopeMarker { public Guid Id { get; } = Guid.NewGuid(); public bool Caught, Failed, Tail; }
    public sealed class FailingCommand : Queueable, IShouldQueue
    {
        public static readonly AsyncLocal<Action?> OnFailed = new();
        public void Handle(ScopeMarker value) => throw new InvalidOperationException("failed");
        public void Failed(Exception? error) => OnFailed.Value?.Invoke();
    }
    private sealed class CustomRegistry : IChainCatchCallbackRegistry
    {
        public List<string> Names { get; } = [];
        public Delegate Resolve(string name, IServiceProvider services) { Names.Add(name); return (Action)(() => throw new InvalidOperationException("callback")); }
    }
}
