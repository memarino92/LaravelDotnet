using System.Transactions;
using LaravelDotnet.Bus;
using LaravelDotnet.Cache;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class SyncQueueIntegrationTests
{
    [Fact]
    public void SyncConnectionRunsAsyncCommandsCompletelyBeforeReturningAndRestoresTheCallingContext()
    {
        using var services = new ServiceCollection().AddSingleton(new Trace()).AddLaravelSyncQueue().BuildServiceProvider(validateScopes: true);
        using var scope = services.CreateScope(); var provider = scope.ServiceProvider;
        var trace = provider.GetRequiredService<Trace>();
        provider.GetRequiredService<EventDispatcher>().Listen<JobProcessed>(_ => trace.Messages.Add("processed"));
        var context = SynchronizationContext.Current; var guarded = new GuardedContext();
        try
        {
            SynchronizationContext.SetSynchronizationContext(guarded);
            Assert.Equal(0, provider.GetRequiredService<BusDispatcher>().Dispatch(new AsyncCommand()));
            Assert.Same(guarded, SynchronizationContext.Current);
        }
        finally { SynchronizationContext.SetSynchronizationContext(context); }
        Assert.Equal(new[] { "handled", "processed" }, trace.Messages);
    }
    [Fact]
    public async Task JoinedTransactionsDeferUntilTheOutermostCommitAndSuppressTheCompletedAmbientTransaction()
    {
        using var services = new ServiceCollection().AddSingleton(new Trace()).AddLaravelSyncQueue().BuildServiceProvider();
        using var scope = services.CreateScope(); var queue = scope.ServiceProvider.GetRequiredService<SyncQueue>();
        var trace = scope.ServiceProvider.GetRequiredService<Trace>(); var callbacks = scope.ServiceProvider.GetRequiredService<QueueTransactions>();
        using (var outer = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
        {
            using (var inner = new TransactionScope(TransactionScopeOption.Required, TransactionScopeAsyncFlowOption.Enabled))
            { Assert.Null(queue.Push(new DeferredCommand())); inner.Complete(); }
            Assert.Empty(trace.Messages); outer.Complete();
        }
        await callbacks.Completion;
        Assert.Equal(new[] { "committed" }, trace.Messages);
    }
    [Fact]
    public async Task RollbackDropsJobsAndReleasesUniqueLocksUsingTheOwnerCapturedAtEnqueueTime()
    {
        var unique = new UniqueLocks();
        using var services = new ServiceCollection().AddSingleton(new Trace()).AddSingleton<IUniqueJobLock>(unique).AddLaravelSyncQueue().BuildServiceProvider();
        using var scope = services.CreateScope(); var queue = scope.ServiceProvider.GetRequiredService<SyncQueue>();
        var first = new UniqueDeferredCommand(); var unowned = new OwnedDeferredCommand { UniqueLockOwner = "" };
        using (new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
        { queue.Push(first); queue.Push(unowned); unowned.UniqueLockOwner = "later"; }
        await scope.ServiceProvider.GetRequiredService<QueueTransactions>().Completion;
        Assert.Same(first, Assert.Single(unique.Released)); Assert.Empty(scope.ServiceProvider.GetRequiredService<Trace>().Messages);
    }
    [Fact]
    public async Task DeferredFailuresAreObservableAndExplicitBeforeCommitOverridesTheMarker()
    {
        using var services = new ServiceCollection().AddSingleton(new Trace()).AddLaravelSyncQueue().BuildServiceProvider();
        using var scope = services.CreateScope(); var queue = scope.ServiceProvider.GetRequiredService<SyncQueue>();
        var callbacks = scope.ServiceProvider.GetRequiredService<QueueTransactions>();
        using (var transaction = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
        {
            Assert.Equal(0, queue.Push(new BeforeCommitCommand()));
            Assert.Null(queue.Push(new DeferredFailure())); transaction.Complete();
        }
        await Assert.ThrowsAsync<JobFailure>(() => callbacks.Completion);
        Assert.Equal(new[] { "before" }, scope.ServiceProvider.GetRequiredService<Trace>().Messages);
    }
    [Fact]
    public void PayloadHooksRunInOrderAndSnapshotCommandsAfterTheirMutations()
    {
        using var services = new ServiceCollection().AddSingleton(new Trace()).AddLaravelSyncQueue().BuildServiceProvider();
        using var scope = services.CreateScope(); var queue = scope.ServiceProvider.GetRequiredService<SyncQueue>();
        var command = new MutableCommand { Value = 1 };
        try
        {
            SyncQueue.CreatePayloadUsing((connection, name, payload) =>
            {
                Assert.Equal("sync", connection); Assert.Equal("requested", name);
                ((MutableCommand)((Dictionary<string, object?>)payload["data"]!)["command"]!).Value = 3;
                return new Dictionary<string, object?> { ["data"] = new Dictionary<string, object?> { ["extra"] = "value" } };
            });
            SyncQueue.CreatePayloadUsing((_, _, payload) => { Assert.Equal("value", ((Dictionary<string, object?>)payload["data"]!)["extra"]); return new Dictionary<string, object?>(); });
            queue.Push(command, "requested");
            Assert.Equal(3, command.Value); Assert.Equal(new[] { "3:value:sync" }, scope.ServiceProvider.GetRequiredService<Trace>().Messages);
        }
        finally { SyncQueue.CreatePayloadUsing(null); }
    }
    [Fact]
    public void DefaultUniqueLockReleaseRespectsOwnerTokensInsteadOfDeletingANewerLease()
    {
        using var services = new ServiceCollection().AddLaravelSyncQueue().BuildServiceProvider();
        using var scope = services.CreateScope(); var provider = scope.ServiceProvider;
        var store = provider.GetRequiredService<ArrayCacheStore>();
        var key = "laravel_unique_job:" + typeof(OwnedUniqueCommand).FullName + ":42";
        var first = store.Lock(key); Assert.True(first.Acquire()); first.ForceRelease();
        var current = store.Lock(key); Assert.True(current.Acquire());
        provider.GetRequiredService<SyncQueue>().Push(new OwnedUniqueCommand { UniqueLockOwner = first.Owner });
        Assert.True(current.IsOwnedByCurrentProcess());
        provider.GetRequiredService<SyncQueue>().Push(new OwnedUniqueCommand { UniqueLockOwner = current.Owner });
        Assert.False(current.IsLocked());
    }
    [Fact]
    public void ValueTaskResultsAndAsyncFailureCallbacksFinishBeforeTheirEvents()
    {
        using var services = new ServiceCollection().AddSingleton(new Trace()).AddLaravelSyncQueue().BuildServiceProvider();
        using var scope = services.CreateScope(); var provider = scope.ServiceProvider; var queue = provider.GetRequiredService<SyncQueue>();
        Assert.Equal(0, queue.Push(new ValueTaskCommand()));
        Assert.Equal(new[] { "value-task" }, provider.GetRequiredService<Trace>().Messages);
        QueueJob? failed = null; provider.GetRequiredService<EventDispatcher>().Listen<JobFailed>(value => { Assert.True(value.Job.IsReleased); failed = value.Job; });
        var command = new AsyncFailureCommand();
        Assert.Throws<JobFailure>(() => queue.Push(command)); Assert.NotNull(failed); Assert.Null(command.Job);
    }
    [Fact]
    public void RegisteringTheSyncDriverRetainsAnExplicitKeyedQueueConnection()
    {
        var selected = new SelectedQueue();
        using var services = new ServiceCollection().AddKeyedSingleton<IQueue>("sync", selected).AddLaravelSyncQueue().BuildServiceProvider();
        using var scope = services.CreateScope();
        Assert.Equal("selected", scope.ServiceProvider.GetRequiredService<BusDispatcher>().Dispatch(new AsyncCommand()));
        Assert.Equal(1, selected.Count);
    }
    private sealed class Trace { public List<string> Messages { get; } = []; }
    private sealed class GuardedContext : SynchronizationContext { public override void Post(SendOrPostCallback callback, object? state) => throw new InvalidOperationException("A synchronous queue must not capture its blocked caller context."); }
    private sealed class AsyncCommand : IShouldQueue
    { public async Task Handle(Trace trace) { await Task.Yield(); trace.Messages.Add("handled"); } }
    private sealed class DeferredCommand : IShouldQueueAfterCommit
    { public void Handle(Trace trace) { Assert.Null(Transaction.Current); trace.Messages.Add("committed"); } }
    private sealed class UniqueDeferredCommand : IShouldBeUnique { public bool AfterCommit => true; public void Handle(Trace trace) => trace.Messages.Add("unexpected"); }
    private sealed class OwnedDeferredCommand : Queueable, IShouldBeUnique, IShouldQueueAfterCommit { public void Handle(Trace trace) => trace.Messages.Add("unexpected"); }
    private sealed class UniqueLocks : IUniqueJobLock { public List<object> Released { get; } = []; public void Release(object command) => Released.Add(command); }
    private sealed class BeforeCommitCommand : Queueable, IShouldQueueAfterCommit
    { public BeforeCommitCommand() => AfterCommit = false; public void Handle(Trace trace) => trace.Messages.Add("before"); }
    private sealed class JobFailure : Exception { }
    private sealed class DeferredFailure : IShouldQueueAfterCommit { public void Handle() => throw new JobFailure(); }
    private sealed class OwnedUniqueCommand : Queueable, IShouldBeUnique
    { public string UniqueId => "42"; public void Handle() { } }
    private sealed class ValueTaskCommand
    { public async ValueTask<int> Handle(Trace trace) { await Task.Yield(); trace.Messages.Add("value-task"); return 7; } }
    private sealed class AsyncFailureCommand : IInteractsWithQueue
    {
        public QueueJob? Job { get; set; }
        public async Task Handle() { await Task.Yield(); throw new JobFailure(); }
        public async ValueTask Failed(Exception? error) { await Task.Yield(); Job!.Release(); }
    }
    private sealed class SelectedQueue : IQueue
    {
        public int Count;
        public object? Push(object command, string? queue = null) { Count++; return "selected"; }
        public object? Later(object delay, object command, string? queue = null) => Push(command, queue);
        public void Bulk(IReadOnlyList<object> commands, string? queue = null) { foreach (var command in commands) Push(command, queue); }
    }
    private sealed class MutableCommand : IInteractsWithQueue
    {
        public int Value { get; set; }
        public QueueJob? Job { get; set; }
        public void Handle(Trace trace) { trace.Messages.Add(Value + ":" + ((Dictionary<string, object?>)Job!.Payload["data"]!)["extra"] + ":" + Job.Queue); Value = 99; }
    }
}
