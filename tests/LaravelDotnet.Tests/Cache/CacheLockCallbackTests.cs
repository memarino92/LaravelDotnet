using LaravelDotnet.Cache;
using Xunit;

namespace LaravelDotnet.Tests.Cache;

// Shared lock contracts from Laravel tests/Integration/Cache/FileCacheLockTest.php.
public class CacheLockCallbackTests
{
    [Fact]
    public async Task BlockReturnsCallbackResultAndReleasesOnSuccessOrFailure()
    {
        var store = new ArrayCacheStore();
        var handle = store.Lock("foo");
        Assert.True(handle.IsOwnedBy(null));
        var result = await handle.BlockAsync(TimeSpan.Zero, _ =>
        {
            Assert.True(handle.IsOwnedByCurrentProcess());
            return Task.FromResult("taylor");
        });
        Assert.Equal("taylor", result);
        await Assert.ThrowsAsync<InvalidOperationException>(() => handle.BlockAsync<int>(TimeSpan.Zero,
            _ => Task.FromException<int>(new InvalidOperationException("failed"))));
        Assert.True(store.Lock("foo").Acquire());
    }

    [Fact]
    public async Task TimeoutAndCancellationPreserveTheCurrentOwner()
    {
        var store = new ArrayCacheStore();
        var first = store.Lock("foo");
        var second = store.Lock("foo");
        Assert.True(first.Acquire());
        await Assert.ThrowsAsync<TimeoutException>(() => second.BlockAsync(TimeSpan.Zero));
        using var cancellation = new CancellationTokenSource();
        var pending = second.BlockAsync(TimeSpan.FromMinutes(1), cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.True(first.IsOwnedByCurrentProcess());
    }

    [Fact]
    public async Task BlockingAcquisitionRetriesAfterOwnerReleases()
    {
        var store = new ArrayCacheStore();
        var first = store.Lock("foo");
        var second = store.Lock("foo");
        Assert.True(first.Acquire());
        var waiting = second.BlockAsync(TimeSpan.FromSeconds(30), retryInterval: TimeSpan.FromMilliseconds(5));
        Assert.False(waiting.IsCompleted);
        Assert.True(first.Release());
        await waiting;
        Assert.True(second.IsOwnedByCurrentProcess());
        Assert.True(second.Release());
    }

    [Fact]
    public void TryRunSkipsBusyLockAndPreservesAReplacementOwnerOnExit()
    {
        var clock = new ManualClock();
        var store = new ArrayCacheStore(clock);
        var first = store.Lock("foo", TimeSpan.FromSeconds(1));
        var second = store.Lock("foo");
        Assert.True(first.TryRun(() =>
        {
            Assert.False(second.TryRun(() => Assert.Fail("Busy lock ran the callback.")));
            clock.Advance(TimeSpan.FromSeconds(1));
            Assert.True(second.Acquire());
        }));
        Assert.True(second.IsOwnedByCurrentProcess());
        second.Release();
        Assert.Throws<InvalidOperationException>(() => first.TryRun(() => throw new InvalidOperationException()));
        Assert.False(first.IsLocked());
    }
}
