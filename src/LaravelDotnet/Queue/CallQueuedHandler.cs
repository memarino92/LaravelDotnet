using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using LaravelDotnet.Bus;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Support;
using LaravelDotnet.Pipeline;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public delegate ValueTask<object?> QueueNext(object command);
public delegate ValueTask<object?> QueueMiddleware(object command, QueueNext next);
public interface IQueueMiddleware { ValueTask<object?> HandleAsync(object command, QueueNext next); }
public interface IQueueMiddlewareWithServices { ValueTask<object?> HandleAsync(object command, QueueNext next, IServiceProvider services); }
public interface IQueueMiddlewareProvider { IEnumerable<object?> GetMiddleware(); }
public interface IShouldBeUniqueUntilProcessing : IShouldBeUnique { }
internal interface IQueueRuntimeAwareCommand { void SetQueueServices(IServiceProvider services); }
internal interface IQueueFailureCallback { ValueTask InvokeFailedAsync(Exception? error); }

/// <summary>Restores a captured command and executes its queue middleware and bus handler.</summary>
public sealed class CallQueuedHandler(IServiceProvider services, BusDispatcher? dispatcher = null)
{
    private readonly BusDispatcher bus = dispatcher ?? services.GetService<BusDispatcher>() ?? new BusDispatcher(services);
    public async ValueTask CallAsync(QueueJob job, IQueueCommandSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(job); ArgumentNullException.ThrowIfNull(snapshot);
        object command;
        try { command = snapshot is IServiceAwareQueueCommandSnapshot scoped ? scoped.Restore(services) : snapshot.Restore(); }
        catch (ModelNotFoundException error)
        {
            ReleaseUniqueViaContext(job);
            if (Arr.Truthy(job.Payload.GetValueOrDefault("deleteWhenMissingModels")))
            {
                RecordMissingModelSuccess(job, snapshot.CommandType);
                job.Delete();
            }
            else job.Fail(error);
            return;
        }
        if (command is IQueueRuntimeAwareCommand runtime) runtime.SetQueueServices(services);
        if (command is Queueable debounced && Arr.Truthy(debounced.DebounceOwner))
        {
            var currentOwner = services.GetRequiredService<DebounceLock>().GetCurrentOwner(command);
            if (currentOwner is not null && currentOwner != debounced.DebounceOwner)
            {
                services.GetService<LaravelDotnet.Events.EventDispatcher>()?.DispatchEvent(new Events.JobDebounced(job.ConnectionName, job, command));
                job.Delete(); return;
            }
        }
        job.ResolvedJob = command;
        if (command is IInteractsWithQueue aware) aware.Job = job;
        var released = false;
        var untilProcessing = QueueUniqueness.UntilProcessing(command);
        bool CanRelease() => job.Attempts <= 1 || command is Queueable { UniqueLockOwner.Length: > 0 };
        void ReleaseUnique() { if (QueueUniqueness.IsUnique(command)) services.GetRequiredService<IUniqueJobLock>().Release(command); }
        QueueNext pipeline = async value =>
        {
            if (untilProcessing && CanRelease()) { ReleaseUnique(); released = true; }
            if (command is Queueable debounceCommand && Arr.Truthy(debounceCommand.DebounceOwner)) services.GetRequiredService<DebounceLock>().ReleaseMaxWait(command);
            var handler = bus.GetCommandHandler(value);
            if (handler is IInteractsWithQueue handlerContext) handlerContext.Job = job;
            return await AwaitResult(bus.DispatchNow(value, handler)).ConfigureAwait(false);
        };
        job.SetRunningCommand(command);
        try
        {
            var stages = Middleware(command).ToArray();
            for (var index = stages.Length - 1; index >= 0; index--) { var stage = stages[index]; var next = pipeline; pipeline = value => InvokeStage(stage, value, next); }
            try { await pipeline(command).ConfigureAwait(false); }
            finally { if (!released && untilProcessing && !job.IsReleased && CanRelease()) ReleaseUnique(); }
        }
        finally { await job.ClearRunningCommandAsync().ConfigureAwait(false); }
        if (!job.IsReleased && !untilProcessing) ReleaseUnique();
        if (!job.HasFailed && !job.IsReleased)
        {
            if (command is Queueable chained) chained.DispatchNextJobInChain(services);
            if (command is IBatchable batchable && command is IInteractsWithQueue && batchable.Batch(services) is { } batch) batch.RecordSuccessfulJob(job.Uuid ?? "");
        }
        if (!job.IsDeletedOrReleased) job.Delete();
    }
    public async ValueTask FailedAsync(IQueueCommandSnapshot snapshot, Exception? error, QueueJob? job = null, IReadOnlyDictionary<string, object?>? data = null, string? uuid = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        object command;
        try { command = snapshot is IServiceAwareQueueCommandSnapshot scoped ? scoped.Restore(services) : snapshot.Restore(); }
        catch (ModelNotFoundException)
        {
            RecordMissingModelFailure(data ?? PayloadData(job), uuid ?? job?.Uuid ?? "", error);
            throw;
        }
        if (command is IQueueRuntimeAwareCommand runtime) runtime.SetQueueServices(services);
        if (job is not null)
        {
            job.ResolvedJob = command;
            if (command is IInteractsWithQueue aware) aware.Job = job;
        }
        if (QueueUniqueness.IsUnique(command) && !QueueUniqueness.UntilProcessing(command))
            services.GetRequiredService<IUniqueJobLock>().Release(command);
        if (command is IBatchable batchable && batchable.Batch(services) is { } batch) batch.RecordFailedJob(uuid ?? job?.Uuid ?? "", error);
        if (command is Queueable chained) chained.InvokeChainCatchCallbacks(error, services);
        if (command is IQueueFailureCallback callback) { await callback.InvokeFailedAsync(error).ConfigureAwait(false); return; }
        if (command.GetType().GetMethod("Failed", BindingFlags.Public | BindingFlags.Instance) is { } method)
        {
            var parameters = method.GetParameters(); var arguments = new object?[parameters.Length];
            for (var index = 0; index < arguments.Length; index++) arguments[index] = index == 0 ? error : parameters[index].HasDefaultValue ? parameters[index].DefaultValue : throw new InvalidOperationException("Not enough queue handler arguments.");
            await AwaitResult(Invoke(command, method, arguments)).ConfigureAwait(false);
        }
    }
    private void ReleaseUniqueViaContext(QueueJob job)
    {
        var registered = services.GetService<IServiceProviderIsService>();
        if (registered is not null && !registered.IsService(typeof(LaravelDotnet.Cache.CacheStoreRegistry))) return;
        var registry = services.GetService<LaravelDotnet.Cache.CacheStoreRegistry>();
        if (registry is null) return;
        if (job.Payload.GetValueOrDefault("hiddenContext") is not IReadOnlyDictionary<string, object?> context) return;
        if (context.GetValueOrDefault("laravel_unique_job_cache_store") is not string store || !Arr.Truthy(store) ||
            context.GetValueOrDefault("laravel_unique_job_key") is not string key || !Arr.Truthy(key)) return;
        var cache = registry.Store(store).Store;
        var owner = context.GetValueOrDefault("laravel_unique_job_lock_owner");
        if (owner is string { Length: > 0 } token) cache.RestoreLock(key, token).Release();
        else if (owner is null or "") cache.Lock(key).ForceRelease();
    }
    private static IReadOnlyDictionary<string, object?>? PayloadData(QueueJob? job) => job?.Payload.GetValueOrDefault("data") as IReadOnlyDictionary<string, object?>;
    private bool BatchRepositoryIsRegistered() => services.GetService<IServiceProviderIsService>()?.IsService(typeof(IBatchRepository)) ?? true;
    private void RecordMissingModelSuccess(QueueJob job, Type commandType)
    {
        if (!typeof(IBatchable).IsAssignableFrom(commandType) || !BatchRepositoryIsRegistered()) return;
        if (PayloadData(job)?.GetValueOrDefault("batchId") is not string { Length: > 0 } id || job.Uuid is null || job.Uuid.Length == 0) return;
        services.GetService<IBatchRepository>()?.Find(id)?.RecordSuccessfulJob(job.Uuid!);
    }
    private void RecordMissingModelFailure(IReadOnlyDictionary<string, object?>? data, string uuid, Exception? error)
    {
        if (!BatchRepositoryIsRegistered() || data?.GetValueOrDefault("batchId") is not string { Length: > 0 } id || uuid.Length == 0) return;
        services.GetService<IBatchRepository>()?.Find(id)?.RecordFailedJob(uuid, error);
    }
    private static IEnumerable<object?> Middleware(object command)
    {
        if (command is IQueueMiddlewareProvider provider)
            foreach (var stage in provider.GetMiddleware()) yield return stage;
        else if (command.GetType().GetMethod("Middleware", BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes) is { } method)
        {
            if (Invoke(command, method, []) is not IEnumerable values) throw new InvalidOperationException("Job Middleware() must return middleware stages.");
            foreach (var stage in values) yield return stage;
        }
        if (command is Queueable options) { foreach (var stage in options.Middleware) yield return stage; }
        else
        {
            var type = command.GetType();
            var value = type.GetProperty("Middleware", BindingFlags.Public | BindingFlags.Instance)?.GetValue(command) ?? type.GetField("Middleware", BindingFlags.Public | BindingFlags.Instance)?.GetValue(command);
            if (value is IEnumerable values) foreach (var stage in values) yield return stage;
        }
    }
    private async ValueTask<object?> InvokeStage(object? stage, object command, QueueNext next)
    {
        if (stage is Type type) stage = ActivatorUtilities.GetServiceOrCreateInstance(services, type);
        return stage switch
        {
            IQueueMiddlewareWithServices middleware => await middleware.HandleAsync(command, next, services).ConfigureAwait(false),
            IQueueMiddleware middleware => await middleware.HandleAsync(command, next).ConfigureAwait(false),
            QueueMiddleware middleware => await middleware(command, next).ConfigureAwait(false),
            Pipe<object?> middleware => await AwaitResult(middleware(command, value => RunNext(next, value!))).ConfigureAwait(false),
            IPipe<object?> middleware => await AwaitResult(middleware.Handle(command, value => RunNext(next, value!))).ConfigureAwait(false),
            _ => throw new InvalidOperationException("Queue middleware must implement IQueueMiddleware, IQueueMiddlewareWithServices or IPipe<object?>, or be a QueueMiddleware or Pipe<object?> delegate."),
        };
    }
    private static object? RunNext(QueueNext next, object command)
    {
        var context = SynchronizationContext.Current;
        try { SynchronizationContext.SetSynchronizationContext(null); return next(command).AsTask().GetAwaiter().GetResult(); }
        finally { SynchronizationContext.SetSynchronizationContext(context); }
    }
    internal static async ValueTask<object?> AwaitResult(object? result)
    {
        if (result is ValueTask valueTask) { await valueTask.ConfigureAwait(false); return null; }
        if (result is not null && result.GetType().IsGenericType && result.GetType().GetGenericTypeDefinition() == typeof(ValueTask<>))
            result = Invoke(result, result.GetType().GetMethod("AsTask")!, []);
        if (result is Task task)
        {
            await task.ConfigureAwait(false);
            var property = task.GetType().GetProperty("Result");
            return property?.PropertyType.FullName == "System.Threading.Tasks.VoidTaskResult" ? null : property?.GetValue(task);
        }
        return result;
    }
    private static object? Invoke(object target, MethodInfo method, object?[] arguments)
    {
        try { return method.Invoke(target, arguments); }
        catch (TargetInvocationException error) when (error.InnerException is not null) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
    }
}
