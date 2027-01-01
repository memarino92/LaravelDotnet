using System.Text.Json;
using LaravelDotnet.Cache;
using Microsoft.Extensions.Caching.Distributed;

namespace LaravelDotnet.Queue;

public sealed class RepositoryAwsCredentialStore(CacheRepository repository) : IAwsCredentialStore, IAwsCredentialRefreshLockStore
{
    private readonly CacheRepository cache = repository ?? throw new ArgumentNullException(nameof(repository));
    public ValueTask<AwsCredentialSet?> GetAsync(string key, CancellationToken cancellationToken = default) { cancellationToken.ThrowIfCancellationRequested(); return ValueTask.FromResult(cache.Get(key) as AwsCredentialSet); }
    public ValueTask PutAsync(string key, AwsCredentialSet credentials, TimeSpan? ttl, CancellationToken cancellationToken = default) { cancellationToken.ThrowIfCancellationRequested(); cache.Put(key, credentials, ttl); return ValueTask.CompletedTask; }
    public ValueTask ForgetAsync(string key, CancellationToken cancellationToken = default) { cancellationToken.ThrowIfCancellationRequested(); cache.Forget(key); return ValueTask.CompletedTask; }
    public async ValueTask<IAsyncDisposable> AcquireRefreshLockAsync(string key, TimeSpan lease, TimeSpan wait, CancellationToken cancellationToken = default)
    {
        var handle = cache.Store.Lock(key, lease); await handle.BlockAsync(wait, cancellationToken).ConfigureAwait(false); return new Lease(handle);
    }
    private sealed class Lease(ArrayCacheStore.CacheLock handle) : IAsyncDisposable { public ValueTask DisposeAsync() { handle.Release(); return ValueTask.CompletedTask; } }
}

/// <summary>Credential serialization over an application-owned distributed cache. Locking is an optional separate store capability.</summary>
public sealed class DistributedAwsCredentialStore(IDistributedCache cache) : IAwsCredentialStore
{
    private readonly IDistributedCache store = cache ?? throw new ArgumentNullException(nameof(cache));
    public async ValueTask<AwsCredentialSet?> GetAsync(string key, CancellationToken cancellationToken = default)
    { var bytes = await store.GetAsync(key, cancellationToken).ConfigureAwait(false); return bytes is null ? null : JsonSerializer.Deserialize<AwsCredentialSet>(bytes); }
    public async ValueTask PutAsync(string key, AwsCredentialSet credentials, TimeSpan? ttl, CancellationToken cancellationToken = default) =>
        await store.SetAsync(key, JsonSerializer.SerializeToUtf8Bytes(credentials), new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl }, cancellationToken).ConfigureAwait(false);
    public async ValueTask ForgetAsync(string key, CancellationToken cancellationToken = default) => await store.RemoveAsync(key, cancellationToken).ConfigureAwait(false);
}
