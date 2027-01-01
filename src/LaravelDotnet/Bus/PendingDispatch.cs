using System.Dynamic;
using System.Reflection;
using System.Runtime.ExceptionServices;
using LaravelDotnet.Queue;
using LaravelDotnet.Events;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Bus;

/// <summary>Configures a command before explicit or scope-based dispatch.</summary>
public sealed partial class PendingDispatch(IServiceProvider services, Queueable job) : DynamicObject, IDisposable
{
    private readonly IServiceProvider services = services ?? throw new ArgumentNullException(nameof(services));
    private readonly Queueable job = job ?? throw new ArgumentNullException(nameof(job));
    private bool dispatched;
    private object? result;
    public bool AfterResponseEnabled { get; private set; }
    public Queueable GetJob() => job;
    public PendingDispatch OnConnection(object? connection) { job.OnConnection(connection); return this; }
    public PendingDispatch OnQueue(object? queue) { job.OnQueue(queue); return this; }
    public PendingDispatch OnGroup(object? group) { job.OnGroup(group); return this; }
    public PendingDispatch WithDeduplicator(Delegate? callback) { job.WithDeduplicator(callback); return this; }
    public PendingDispatch AllOnConnection(object? connection) { job.AllOnConnection(connection); return this; }
    public PendingDispatch AllOnQueue(object? queue) { job.AllOnQueue(queue); return this; }
    public PendingDispatch WithDelay(object? delay) { job.WithDelay(delay); return this; }
    public PendingDispatch WithoutDelay() { job.WithoutDelay(); return this; }
    public PendingDispatch AfterCommit() { job.AfterCommitDispatch(); return this; }
    public PendingDispatch BeforeCommit() { job.BeforeCommitDispatch(); return this; }
    public PendingDispatch Chain(IEnumerable<object?> jobs) { job.Chain(jobs); return this; }
    public PendingDispatch AfterResponse(bool enabled = true) { AfterResponseEnabled = enabled; return this; }
    public PendingDispatch Invoke(string method, params object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(method);
        try { job.GetType().InvokeMember(method, BindingFlags.InvokeMethod | BindingFlags.Public | BindingFlags.Instance | BindingFlags.OptionalParamBinding, null, job, arguments); }
        catch (TargetInvocationException error) when (error.InnerException is not null) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        return this;
    }
    public override bool TryInvokeMember(InvokeMemberBinder binder, object?[]? args, out object? result)
    { result = Invoke(binder.Name, args ?? []); return true; }
    public object? Dispatch()
    {
        if (dispatched) return result;
        dispatched = true;
        if (job is IPreparesForDispatch preparation && preparation.PrepareForDispatch() is false) return null;
        UniqueLock? unique = null;
        if (job is IShouldBeUnique)
        {
            unique = services.GetRequiredService<UniqueLock>();
            if (!unique.Acquire(job))
            {
                services.GetService<EventDispatcher>()?.DispatchEvent(new LaravelDotnet.Queue.Events.UniqueJobSkipped(job));
                return null;
            }
        }
        var context = services.GetService<QueueDispatchContext>();
        try
        {
            if (unique is not null && context is not null)
            {
                context.AddHidden("laravel_unique_job_cache_store", services.GetRequiredService<LaravelDotnet.Cache.CacheStoreRegistry>().FindName(unique.SelectStore(job)));
                context.AddHidden("laravel_unique_job_key", UniqueLock.GetKey(job));
                context.AddHidden("laravel_unique_job_lock_owner", job.UniqueLockOwner);
            }
            if (QueueConfiguration.DebounceFor(job) is { } delay)
            {
                if (job is IShouldBeUnique) throw new InvalidOperationException("A debounced job cannot also implement IShouldBeUnique.");
                var lease = services.GetRequiredService<DebounceLock>().Acquire(job, Convert.ToInt32(delay));
                job.DebounceOwner = lease.Owner;
                if (job.Delay is null) job.WithDelay(lease.MaxWaitExceeded ? 0 : delay);
            }
            var bus = services.GetRequiredService<BusDispatcher>();
            if (AfterResponseEnabled)
            {
                var captured = context?.CaptureHidden();
                services.GetRequiredService<IBatchTermination>().Register(() =>
                {
                    if (context is null) bus.DispatchSync(job);
                    else context.Run(captured!, () => bus.DispatchSync(job));
                });
                return null;
            }
            result = bus.Dispatch(job);
            return result;
        }
        catch { unique?.Release(job); throw; }
        finally
        {
            if (unique is not null) context?.ForgetHidden("laravel_unique_job_cache_store", "laravel_unique_job_key", "laravel_unique_job_lock_owner");
        }
    }
    public void Dispose() => Dispatch();
}
