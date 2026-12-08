using LaravelDotnet.Cache;
using Xunit;

namespace LaravelDotnet.Tests.Cache;

// Ported from tests/Cache/CacheArrayStoreTest.php.
public class ArrayCacheLockTests
{
    [Fact]
    public void AcquisitionIsExclusiveUntilTheExactDeadline()
    {
        var clock = new ManualClock();
        var store = new ArrayCacheStore(clock);
        var owner = store.Lock("foo", TimeSpan.FromSeconds(10));
        var other = store.Lock("foo");
        Assert.True(owner.Acquire());
        Assert.False(owner.Acquire());
        clock.Advance(TimeSpan.FromSeconds(10) - TimeSpan.FromMicroseconds(1));
        Assert.False(other.Acquire());
        clock.Advance(TimeSpan.FromMicroseconds(1));
        Assert.False(owner.Refresh());
        Assert.True(other.Acquire());
        Assert.False(owner.Release());
        clock.Advance(TimeSpan.FromDays(36525));
        Assert.False(owner.Acquire());
    }

    [Fact]
    public void RestoringAnOwnerAllowsReleaseAndRefresh()
    {
        var clock = new ManualClock();
        var store = new ArrayCacheStore(clock);
        var first = store.Lock("foo", TimeSpan.FromSeconds(10));
        var stranger = store.RestoreLock("foo", "other");
        var restored = store.RestoreLock("foo", first.Owner);
        Assert.False(restored.IsOwnedByCurrentProcess());
        Assert.True(first.Acquire());
        Assert.True(restored.IsOwnedByCurrentProcess());
        Assert.True(stranger.IsLocked());
        Assert.False(stranger.IsOwnedByCurrentProcess());
        Assert.False(stranger.Refresh());
        Assert.False(stranger.Release());
        clock.Advance(TimeSpan.FromSeconds(5));
        Assert.True(restored.Refresh(TimeSpan.FromSeconds(30)));
        clock.Advance(TimeSpan.FromSeconds(10));
        Assert.False(stranger.Acquire());
        Assert.True(restored.Release());
        Assert.True(stranger.Acquire());
        restored.ForceRelease();
        Assert.False(stranger.Release());
        Assert.False(restored.IsLocked());
    }

    [Fact]
    public void FlushLocksAndFlushValuesOperateIndependently()
    {
        var store = new ArrayCacheStore();
        store.Forever("foo", 1);
        var handle = store.Lock("foo");
        Assert.True(handle.Acquire());
        Assert.True(store.FlushLocks());
        Assert.False(handle.IsLocked());
        Assert.Equal(1, store.Get("foo"));
        Assert.True(handle.Acquire());
        Assert.True(store.Flush());
        Assert.True(handle.IsOwnedByCurrentProcess());
        Assert.Null(store.Get("foo"));
    }

    [Fact]
    public void ConcurrentApplicantsHaveOneOwnerPerStore()
    {
        var store = new ArrayCacheStore();
        var handles = Enumerable.Range(0, 64).Select(_ => store.Lock("shared")).ToArray();
        var winners = handles.AsParallel().Where(handle => handle.Acquire()).ToArray();
        Assert.True(Assert.Single(winners).IsOwnedByCurrentProcess());
        Assert.True(new ArrayCacheStore().Lock("shared").Acquire());
    }
}
