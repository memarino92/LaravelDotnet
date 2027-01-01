using LaravelDotnet.Bus;
using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Bus;

public class PendingDispatchTests
{
    [Fact]
    public void ExplicitDispatchAndDisposeExecuteOnce()
    {
        using var root = new ServiceCollection().AddLaravelSyncQueue().BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); Command.Handled = 0;
        var job = new Command(); using (var pending = new PendingDispatch(scope.ServiceProvider, job))
        {
            Assert.Same(job, pending.GetJob()); Assert.Equal(0, Command.Handled);
            pending.Dispatch(); pending.Dispatch();
        }
        Assert.Equal(1, Command.Handled);
    }
    [Fact]
    public void PreparationRunsBeforeLockAcquisitionAndCanSuppressDispatch()
    {
        using var root = new ServiceCollection().AddLaravelSyncQueue().BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        var job = new PreparedCommand();
        using (var pending = new PendingDispatch(services, job)) pending.Dispatch();
        Assert.Equal(1, job.Preparations);
        Assert.True(services.GetRequiredService<UniqueLock>().Acquire(new PreparedCommand()));
    }
    [Fact]
    public void DuplicateSubmissionEmitsSkipEventAndLeavesTheExistingLease()
    {
        using var root = new ServiceCollection().AddLaravelSyncQueue().BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        var locks = services.GetRequiredService<UniqueLock>(); Assert.True(locks.Acquire(new UniqueCommand()));
        object? skipped = null;
        services.GetRequiredService<LaravelDotnet.Events.EventDispatcher>().Listen<LaravelDotnet.Queue.Events.UniqueJobSkipped>(value => { skipped = value.Job; });
        var duplicate = new UniqueCommand(); using (var pending = new PendingDispatch(services, duplicate)) pending.Dispatch();
        Assert.Same(duplicate, skipped); Assert.False(locks.Acquire(new UniqueCommand()));
    }
    [Fact]
    public void SubmissionFailureReleasesOwnedLeaseAndKeepsExceptionIdentity()
    {
        var failure = new InvalidOperationException("submission");
        using var root = new ServiceCollection().AddLaravelSyncQueue().Configure<BusOptions>(options => options.QueueResolver = (_, _) => new ThrowingQueue(failure)).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        var pending = new PendingDispatch(services, new UniqueCommand());
        Assert.Same(failure, Record.Exception(() => pending.Dispatch()));
        pending.Dispose();
        Assert.True(services.GetRequiredService<UniqueLock>().Acquire(new UniqueCommand()));
    }
    [Fact]
    public void AfterResponseRunsOnlyAtExplicitTerminationAndOnce()
    {
        using var root = new ServiceCollection().AddLaravelSyncQueue().BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider; Command.Handled = 0;
        using (var pending = services.GetRequiredService<BusDispatcher>().Pending(new Command()).AfterResponse()) Assert.Null(pending.Dispatch());
        Assert.Equal(0, Command.Handled);
        var termination = services.GetRequiredService<BatchTermination>(); termination.Terminate(); termination.Terminate();
        Assert.Equal(1, Command.Handled);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingModelUsesPayloadContextAndPreservesNewerOwner(bool stale)
    {
        using var root = new ServiceCollection().AddLaravelSyncQueue().BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        var locks = services.GetRequiredService<UniqueLock>(); var command = new UniqueCommand(); Assert.True(locks.Acquire(command));
        var originalOwner = command.UniqueLockOwner;
        if (stale) { locks.Release(command); Assert.True(locks.Acquire(new UniqueCommand())); }
        var job = new MissingJob(new Dictionary<string, object?>
        {
            ["laravel_unique_job_cache_store"] = "array", ["laravel_unique_job_key"] = UniqueLock.GetKey(command), ["laravel_unique_job_lock_owner"] = originalOwner,
        });
        await services.GetRequiredService<CallQueuedHandler>().CallAsync(job, new MissingSnapshot());
        Assert.True(job.IsDeleted); Assert.Equal(!stale, locks.Acquire(new UniqueCommand()));
    }
    [Fact]
    public void AfterResponseCapturesUniqueContextAndRestoresAmbientValues()
    {
        using var root = new ServiceCollection().AddLaravelSyncQueue().BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        var context = services.GetRequiredService<QueueDispatchContext>();
        context.AddHidden("application", "before");
        var observed = false;
        SyncQueue.CreatePayloadUsing((_, _, payload) =>
        {
            var hidden = Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(payload["hiddenContext"]);
            Assert.Equal("array", hidden["laravel_unique_job_cache_store"]);
            Assert.Equal("before", hidden["application"]); observed = true;
            return new Dictionary<string, object?>();
        });
        try
        {
            using (var pending = services.GetRequiredService<BusDispatcher>().Pending(new SuccessfulUnique()).AfterResponse()) pending.Dispatch();
            Assert.Null(context.GetHidden("laravel_unique_job_key")); Assert.False(observed);
            context.AddHidden("application", "after"); services.GetRequiredService<BatchTermination>().Terminate();
            Assert.True(observed); Assert.Equal("after", context.GetHidden("application"));
            Assert.Null(context.GetHidden("laravel_unique_job_key"));
        }
        finally { SyncQueue.CreatePayloadUsing(null); }
    }
    private sealed class SuccessfulUnique : Queueable, IShouldQueue, IShouldBeUnique { public void Handle() { } }
    private sealed class MissingJob(IReadOnlyDictionary<string, object?> context) : QueueJob
    {
        public override Dictionary<string, object?> Payload => new() { ["deleteWhenMissingModels"] = true, ["hiddenContext"] = context };
    }
    private sealed class MissingSnapshot : IQueueCommandSnapshot
    {
        public Type CommandType => typeof(UniqueCommand); public string Body => "missing";
        public object Restore() => throw new LaravelDotnet.Database.Eloquent.ModelNotFoundException(typeof(UniqueCommand));
    }
    private sealed class ThrowingQueue(Exception failure) : IQueue
    {
        public object? Push(object command, string? queue = null) => throw failure;
        public object? Later(object delay, object command, string? queue = null) => throw failure;
        public void Bulk(IReadOnlyList<object> commands, string? queue = null) => throw failure;
    }
    private sealed class PreparedCommand : Queueable, IShouldBeUnique, IPreparesForDispatch
    {
        public int Preparations;
        public object? PrepareForDispatch() { Preparations++; return false; }
    }
    private sealed class UniqueCommand : Queueable, IShouldQueue, IShouldBeUnique { public void Handle() => throw new Exception("Duplicate executed"); }
    private sealed class Command : Queueable, IShouldQueue
    {
        public static int Handled;
        public void Handle() => Handled++;
    }
}
