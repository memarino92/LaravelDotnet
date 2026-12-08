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

        public bool IsOwnedBy(string owner)
        {
            lock (store.gate)
                return store.leases.TryGetValue(name, out var lease) && lease.Owner == owner;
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

        private Lease NewLease(DateTimeOffset now, TimeSpan ttl) =>
            new(Owner, ttl == TimeSpan.Zero ? null : now + ttl);
    }
}
