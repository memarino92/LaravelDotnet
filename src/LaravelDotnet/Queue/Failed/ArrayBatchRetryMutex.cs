using LaravelDotnet.Cache;

namespace LaravelDotnet.Queue.Failed;

/// <summary>Returns an owned lease, or null when another retry operation holds the identity.</summary>
public interface IBatchRetryMutex
{
    IDisposable? TryAcquire(string identity);
}

/// <summary>Process-local batch retry isolation using one-hour, owner-fenced array-cache leases.</summary>
public sealed class ArrayBatchRetryMutex : IBatchRetryMutex
{
    private readonly Func<ArrayCacheStore> selectStore;
    public ArrayBatchRetryMutex(ArrayCacheStore store) : this(() => store) { ArgumentNullException.ThrowIfNull(store); }
    public ArrayBatchRetryMutex(Func<ArrayCacheStore> selectStore) { ArgumentNullException.ThrowIfNull(selectStore); this.selectStore = selectStore; }
    public static string MutexName(string identity) => "framework" + Path.DirectorySeparatorChar + "command-queue:retry-batch-" + identity;
    public IDisposable? TryAcquire(string identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var lease = selectStore().Lock(MutexName(identity), TimeSpan.FromHours(1));
        return lease.Acquire() ? new OwnedLease(lease) : null;
    }
    private sealed class OwnedLease(ArrayCacheStore.CacheLock lease) : IDisposable
    {
        private ArrayCacheStore.CacheLock? owned = lease;
        public void Dispose() => Interlocked.Exchange(ref owned, null)?.Release();
    }
}
