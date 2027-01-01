using LaravelDotnet.Cache;
using LaravelDotnet.Queue;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class AwsCredentialCachePolicyTests
{
    [Theory]
    [InlineData(60, 1)]
    [InlineData(61, 0)]
    public async Task RefreshBoundaryIsStrictlyBeyondSixtySeconds(int lifetime, int expectedCalls)
    {
        var clock = new AwsCredentialCacheTests.Clock(); var repository = new CacheRepository(new ArrayCacheStore(clock)); repository.Put("key", Set("cached", clock.GetUtcNow().AddSeconds(lifetime)));
        var calls = 0; var result = await new AwsCredentialCache(() => repository, clock: clock).ResolveAsync("key", () => { calls++; return Task.FromResult(Set("fresh", clock.GetUtcNow().AddHours(1))); });
        Assert.Equal(expectedCalls, calls); Assert.Equal(expectedCalls == 0 ? "cached" : "fresh", result.AccessKey);
    }
    [Fact]
    public async Task NearExpiryResultsEvictBothStoresAndPermanentCredentialsHaveNoTtl()
    {
        var clock = new AwsCredentialCacheTests.Clock(); var primary = new CacheRepository(new ArrayCacheStore(clock)); var fallback = new CacheRepository(new ArrayCacheStore(clock));
        primary.Put("key", Set("old", clock.GetUtcNow().AddSeconds(10))); fallback.Put("key", Set("old", clock.GetUtcNow().AddSeconds(10)));
        var cache = new AwsCredentialCache(() => primary, () => fallback, clock); var close = Set("close", clock.GetUtcNow().AddSeconds(30));
        Assert.Same(close, await cache.ResolveAsync("key", () => Task.FromResult(close))); Assert.Null(primary.Get("key")); Assert.Null(fallback.Get("key"));
        var permanent = Set("permanent"); await cache.ResolveAsync("key", () => Task.FromResult(permanent)); clock.Now = clock.Now.AddYears(5);
        Assert.Same(permanent, await cache.ResolveAsync("key", () => throw new InvalidOperationException("Permanent credentials expired.")));
    }
    [Fact]
    public async Task ConcurrentCachesShareOneRefreshAndRecheckAfterAcquiringTheLease()
    {
        var repository = new CacheRepository(new ArrayCacheStore()); var first = new AwsCredentialCache(() => repository); var second = new AwsCredentialCache(() => repository);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var calls = 0;
        async Task<AwsCredentialSet> Provider() { Interlocked.Increment(ref calls); started.TrySetResult(); await release.Task; return Set("shared", DateTimeOffset.UtcNow.AddHours(1)); }
        var pending = first.ResolveAsync("key", Provider); Task<AwsCredentialSet>? waiting = null;
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5)); waiting = second.ResolveAsync("key", Provider); Assert.False(waiting.IsCompleted); release.TrySetResult();
            var results = await Task.WhenAll(pending, waiting).WaitAsync(TimeSpan.FromSeconds(5)); Assert.Equal(1, calls); Assert.All(results, value => Assert.Equal("shared", value.AccessKey));
        }
        finally { release.TrySetResult(); await Task.WhenAll(waiting is null ? [pending] : new[] { pending, waiting }).WaitAsync(TimeSpan.FromSeconds(5)); }
    }
    [Fact]
    public async Task ProviderFailuresReleaseTheOwnerAndCancellationDoesNotFetch()
    {
        var repository = new CacheRepository(new ArrayCacheStore()); var cache = new AwsCredentialCache(() => repository); var original = new InvalidOperationException("provider failed");
        Assert.Same(original, await Assert.ThrowsAsync<InvalidOperationException>(() => cache.ResolveAsync("key", () => Task.FromException<AwsCredentialSet>(original))));
        var lease = repository.Store.Lock("key:refresh"); Assert.True(lease.Acquire()); lease.Release();
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel(); var called = false;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cache.ResolveAsync("key", () => { called = true; return Task.FromResult(Set("unexpected")); }, cancellation.Token)); Assert.False(called);
        Assert.Equal("recovered", (await cache.ResolveAsync("key", () => Task.FromResult(Set("recovered")))).AccessKey);
    }
    [Fact]
    public async Task DistributedAdapterSerializesStateBetweenIndependentCacheInstances()
    {
        var distributed = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        var one = AwsCredentialCache.UsingStores(() => new DistributedAwsCredentialStore(distributed)); var two = AwsCredentialCache.UsingStores(() => new DistributedAwsCredentialStore(distributed));
        var expiration = DateTimeOffset.UtcNow.AddHours(1); var original = new AwsCredentialSet("shared", "secret", "session", expiration, "123456789012");
        await one.ResolveAsync("key", () => Task.FromResult(original)); var restored = await two.ResolveAsync("key", () => throw new InvalidOperationException("The shared store was not read."));
        Assert.NotSame(original, restored); Assert.Equal(original.AccessKey, restored.AccessKey); Assert.Equal(original.SecretKey, restored.SecretKey); Assert.Equal(original.Token, restored.Token); Assert.Equal(original.ExpiresAt, restored.ExpiresAt); Assert.Equal(original.AccountId, restored.AccountId);
        var bytes = await distributed.GetAsync("key"); Assert.NotNull(bytes); Assert.NotEmpty(bytes);
    }
    private static AwsCredentialSet Set(string key, DateTimeOffset? expiry = null) => new(key, "secret", expiresAt: expiry);
}
