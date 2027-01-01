using LaravelDotnet.Queue.Events;

namespace LaravelDotnet.Support;

/// <summary>Applies Laravel's completion policies to callbacks in the current scope.</summary>
public sealed class DeferredCallbackCompletion(DeferredCallbackCollection callbacks)
{
    public ValueTask AfterResponseAsync(int statusCode) => callbacks.InvokeWhenAsync(callback => statusCode < 400 || callback.Always);
    public ValueTask AfterCommandAsync(int exitCode, bool runningInConsole = true) =>
        callbacks.InvokeWhenAsync(callback => runningInConsole && (exitCode == 0 || callback.Always));
    public ValueTask AfterJobAsync(JobAttempted attempted)
    {
        ArgumentNullException.ThrowIfNull(attempted);
        return attempted.ConnectionName is "sync" or "deferred" ? ValueTask.CompletedTask
            : callbacks.InvokeWhenAsync(callback => attempted.Successful() || callback.Always);
    }

    internal void AfterJob(JobAttempted attempted)
    {
        // EventDispatcher is synchronous. Start callbacks without capturing the
        // blocked caller's synchronization context, as SyncQueue does for jobs.
        var context = SynchronizationContext.Current;
        try { SynchronizationContext.SetSynchronizationContext(null); AfterJobAsync(attempted).AsTask().GetAwaiter().GetResult(); }
        finally { SynchronizationContext.SetSynchronizationContext(context); }
    }
}
