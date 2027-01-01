using Amazon.Runtime;
using LaravelDotnet.Cache;

namespace LaravelDotnet.Queue;

/// <summary>Serializable credential data with the expiration belonging to that exact fetch.</summary>
public sealed class AwsCredentialSet(string accessKey, string secretKey, string? token = null, DateTimeOffset? expiresAt = null, string? accountId = null)
{
    public string AccessKey { get; } = accessKey ?? throw new ArgumentNullException(nameof(accessKey));
    public string SecretKey { get; } = secretKey ?? throw new ArgumentNullException(nameof(secretKey));
    public string? Token { get; } = token;
    public DateTimeOffset? ExpiresAt { get; } = expiresAt;
    public string? AccountId { get; } = accountId;
    public ImmutableCredentials ToSdkCredentials() => new(AccessKey, SecretKey, Token, AccountId);
}

public interface IAwsCredentialStore
{
    ValueTask<AwsCredentialSet?> GetAsync(string key, CancellationToken cancellationToken = default);
    ValueTask PutAsync(string key, AwsCredentialSet credentials, TimeSpan? ttl, CancellationToken cancellationToken = default);
    ValueTask ForgetAsync(string key, CancellationToken cancellationToken = default);
}

/// <summary>Optional shared-backend coordination. Stores without this capability still share cached credentials.</summary>
public interface IAwsCredentialRefreshLockStore
{
    ValueTask<IAsyncDisposable> AcquireRefreshLockAsync(string key, TimeSpan lease, TimeSpan wait, CancellationToken cancellationToken = default);
}

/// <summary>Freshness checks, owner-aware refresh locking and best-effort primary/fallback credential caching.</summary>
public sealed class AwsCredentialCache
{
    public static readonly TimeSpan RefreshWindow = TimeSpan.FromSeconds(60);
    private readonly Func<IAwsCredentialStore>[] stores;
    private readonly TimeProvider time;
    public AwsCredentialCache(Func<CacheRepository> repository, Func<CacheRepository>? fallback = null, TimeProvider? clock = null)
        : this([() => new RepositoryAwsCredentialStore(repository()), .. fallback is null ? Array.Empty<Func<IAwsCredentialStore>>() : [() => new RepositoryAwsCredentialStore(fallback())]], clock)
    { ArgumentNullException.ThrowIfNull(repository); }
    private AwsCredentialCache(Func<IAwsCredentialStore>[] stores, TimeProvider? clock) { this.stores = stores; time = clock ?? TimeProvider.System; }
    public static AwsCredentialCache UsingStores(Func<IAwsCredentialStore> repository, Func<IAwsCredentialStore>? fallback = null, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(repository); return new(fallback is null ? [repository] : [repository, fallback], clock);
    }
    public Task<AwsCredentialSet> ResolveAsync(string key, Func<Task<AwsCredentialSet>> provider, CancellationToken cancellationToken = default)
    { ArgumentNullException.ThrowIfNull(provider); return ResolveAsync(key, _ => provider(), cancellationToken); }
    public async Task<AwsCredentialSet> ResolveAsync(string key, Func<CancellationToken, Task<AwsCredentialSet>> provider, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(key); ArgumentNullException.ThrowIfNull(provider); cancellationToken.ThrowIfCancellationRequested();
        if (await FreshAsync(key, cancellationToken).ConfigureAwait(false) is { } cached) return cached;
        IAsyncDisposable? lease = null;
        try
        {
            foreach (var resolve in stores)
            {
                try
                {
                    if (resolve() is not IAwsCredentialRefreshLockStore locking) continue;
                    lease = await locking.AcquireRefreshLockAsync(key + ":refresh", TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false); break;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception error) when (error is not OutOfMemoryException) { /* An unavailable refresh lock behaves like an unavailable cache store. */ }
            }
            if (lease is not null && await FreshAsync(key, cancellationToken).ConfigureAwait(false) is { } refreshed) return refreshed;
            var credentials = await provider(cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException("The AWS credential provider returned null.");
            var ttl = credentials.ExpiresAt is { } expiry ? expiry.ToUnixTimeSeconds() - time.GetUtcNow().ToUnixTimeSeconds() - (long)RefreshWindow.TotalSeconds : (long?)null;
            foreach (var resolve in stores)
            {
                try
                {
                    if (ttl <= 0) await resolve().ForgetAsync(key, cancellationToken).ConfigureAwait(false);
                    else await resolve().PutAsync(key, credentials, ttl is null ? null : TimeSpan.FromSeconds(ttl.Value), cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception error) when (error is not OutOfMemoryException) { /* Credential resolution succeeds even if every cache write fails. */ }
            }
            return credentials;
        }
        finally { if (lease is not null) try { await lease.DisposeAsync().ConfigureAwait(false); } catch (Exception error) when (error is not OutOfMemoryException) { /* Preserve provider results and exceptions. */ } }
    }
    private async Task<AwsCredentialSet?> FreshAsync(string key, CancellationToken cancellationToken)
    {
        foreach (var resolve in stores)
        {
            try
            {
                var credentials = await resolve().GetAsync(key, cancellationToken).ConfigureAwait(false);
                if (credentials is not null && (credentials.ExpiresAt is null || credentials.ExpiresAt.Value.ToUnixTimeSeconds() - time.GetUtcNow().ToUnixTimeSeconds() > RefreshWindow.TotalSeconds)) return credentials;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception error) when (error is not OutOfMemoryException) { /* Try the fallback store or the credential provider. */ }
        }
        return null;
    }
}
