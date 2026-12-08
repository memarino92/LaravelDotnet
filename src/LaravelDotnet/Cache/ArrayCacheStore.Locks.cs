namespace LaravelDotnet.Cache;

public sealed partial class ArrayCacheStore
{
    private sealed record Lease(string Owner, DateTimeOffset? ExpiresAt)
    {
        public bool IsActive(DateTimeOffset now) => ExpiresAt is null || ExpiresAt > now;
    }

    private readonly Dictionary<string, Lease> leases = new(StringComparer.Ordinal);

    public CacheLock Lock(string name, TimeSpan duration = default, string? owner = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        return new(this, name, duration, owner ?? Guid.NewGuid().ToString("N"));
    }

    public CacheLock RestoreLock(string name, string owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return Lock(name, owner: owner);
    }

    public bool FlushLocks()
    {
        lock (gate)
            leases.Clear();
        return true;
    }

    /// <summary>An owner token and handle to a named lease within one array store.</summary>
    public sealed class CacheLock
    {
        private readonly ArrayCacheStore store;
        private readonly string name;
        private readonly TimeSpan duration;
        public string Owner { get; }

        internal CacheLock(ArrayCacheStore store, string name, TimeSpan duration, string owner)
        {
            this.store = store;
            this.name = name;
            this.duration = duration;
            Owner = owner;
        }

        public bool Acquire()
        {
            lock (store.gate)
            {
                var now = store.clock.GetUtcNow();
                if (store.leases.TryGetValue(name, out var lease) && lease.IsActive(now))
                    return false;
                store.leases[name] = NewLease(now, duration);
                return true;
            }
        }

        public bool Refresh(TimeSpan? newDuration = null)
        {
            lock (store.gate)
            {
                var now = store.clock.GetUtcNow();
                if (!store.leases.TryGetValue(name, out var lease) || lease.Owner != Owner || !lease.IsActive(now))
                    return false;
                store.leases[name] = NewLease(now, newDuration ?? duration);
                return true;
            }
        }

        public bool IsOwnedBy(string? owner)
        {
            lock (store.gate)
                return store.leases.GetValueOrDefault(name)?.Owner == owner;
        }

        public bool IsOwnedByCurrentProcess() => IsOwnedBy(Owner);

        public bool IsLocked()
        {
            lock (store.gate)
                return store.leases.ContainsKey(name);
        }

        public bool Release()
        {
            lock (store.gate)
                return store.leases.TryGetValue(name, out var lease) && lease.Owner == Owner && store.leases.Remove(name);
        }

        public void ForceRelease()
        {
            lock (store.gate)
                store.leases.Remove(name);
        }

        public bool TryRun(Action callback)
        {
            ArgumentNullException.ThrowIfNull(callback);
            if (!Acquire()) return false;
            try
            {
                callback();
                return true;
            }
            finally
            {
                Release();
            }
        }

        /// <summary>Waits for ownership. The caller releases the lock after this method returns.</summary>
        public async Task BlockAsync(TimeSpan wait, CancellationToken cancellationToken = default,
            TimeSpan? retryInterval = null)
        {
            var interval = retryInterval ?? TimeSpan.FromMilliseconds(250);
            if (interval < TimeSpan.FromMilliseconds(1) || interval.TotalMilliseconds > int.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(retryInterval));
            var start = store.clock.GetTimestamp();
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Acquire()) return;
                // Laravel exits when another full polling interval would reach the deadline.
                var elapsed = store.clock.GetElapsedTime(start);
                if (wait <= elapsed || interval >= wait - elapsed)
                    throw new TimeoutException($"Timed out acquiring cache lock '{name}'.");
                await Task.Delay(interval, store.clock, cancellationToken).ConfigureAwait(false);
            }
        }

        public async Task<T> BlockAsync<T>(TimeSpan wait, Func<CancellationToken, Task<T>> callback,
            CancellationToken cancellationToken = default, TimeSpan? retryInterval = null)
        {
            ArgumentNullException.ThrowIfNull(callback);
            await BlockAsync(wait, cancellationToken, retryInterval).ConfigureAwait(false);
            try
            {
                return await callback(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                Release();
            }
        }

        private Lease NewLease(DateTimeOffset now, TimeSpan ttl) =>
            new(Owner, ttl == TimeSpan.Zero ? null : now + ttl);
    }
}
