using LaravelDotnet.Cache;
using Xunit;

namespace LaravelDotnet.Tests.Cache;

internal sealed class ManualClock : TimeProvider
{
    private DateTimeOffset now = DateTimeOffset.UnixEpoch.AddMilliseconds(500);
    public override DateTimeOffset GetUtcNow() => now;
    public void Advance(TimeSpan interval) => now += interval;
}

// Laravel tests/Cache/CacheArrayStoreTest.php
public class ArrayCacheStoreTests
{
    [Fact]
    public void ExpiresAtTheExactDeadlineAndRetainsExpirationInSnapshot()
    {
        var clock = new ManualClock();
        var cache = new ArrayCacheStore(clock);
        var ttl = TimeSpan.FromSeconds(1);
        Assert.True(cache.Put("hello", "world", ttl));
        var snapshot = cache.All();
        Assert.Equal(new CacheEntry("world", clock.GetUtcNow() + ttl), snapshot["hello"]);
        clock.Advance(TimeSpan.FromMilliseconds(999));
        Assert.Equal("world", cache.Get("hello"));
        clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Null(cache.Get("hello"));
        Assert.Empty(cache.All());
        Assert.Single(snapshot);
    }

    [Fact]
    public void TouchExtendsLiteralKeysAndCannotReviveExpiredEntries()
    {
        var clock = new ManualClock();
        var cache = new ArrayCacheStore(clock);
        cache.Put("profile", new { name = "value" }, TimeSpan.FromSeconds(30));
        Assert.False(cache.Touch("profile.value.name", TimeSpan.FromSeconds(60)));
        cache.Put("profile.name", "value", TimeSpan.FromSeconds(30));
        Assert.True(cache.Touch("profile.name", TimeSpan.FromSeconds(60)));
        clock.Advance(TimeSpan.FromSeconds(45));
        Assert.Equal("value", cache.Get("profile.name"));
        Assert.False(cache.Touch("profile", TimeSpan.FromMinutes(1)));
        Assert.Null(cache.Get("profile"));
    }

    [Fact]
    public void BulkReadsIncludeMissesAndValuesAreStoredByReference()
    {
        var cache = new ArrayCacheStore();
        var list = new List<string>();
        Assert.True(cache.Forever("foo", list));
        list.Add("updated");
        Assert.True(cache.PutMany(new Dictionary<string, object?> { ["fizz"] = "buz", ["quz"] = "baz" }, TimeSpan.FromMinutes(1)));
        var result = cache.Many(["foo", "fizz", "quz", "norf"]);
        Assert.Same(list, result["foo"]);
        Assert.Equal("buz", result["fizz"]);
        Assert.Equal("baz", result["quz"]);
        Assert.Null(result["norf"]);
        Assert.True(cache.Forget("foo"));
        Assert.False(cache.Forget("foo"));
        Assert.True(cache.Flush());
        Assert.Empty(cache.All());
    }

    [Theory]
    [InlineData("1", 2L)]
    [InlineData("I am string", 1L)]
    [InlineData(" -3.9 trailing", -2L)]
    public void CountersCastValuesAndKeepTheirDeadline(string value, long expected)
    {
        var clock = new ManualClock();
        var cache = new ArrayCacheStore(clock);
        cache.Put("foo", value, TimeSpan.FromSeconds(10));
        var deadline = cache.All()["foo"].ExpiresAt;
        clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(expected, cache.Increment("foo"));
        Assert.Equal(expected - 2, cache.Decrement("foo", 2));
        Assert.Equal(deadline, cache.All()["foo"].ExpiresAt);
        clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(1L, cache.Increment("foo"));
        clock.Advance(TimeSpan.FromDays(3650));
        Assert.Equal(1L, cache.Get("foo"));
    }

    [Fact]
    public void ConcurrentIncrementsOfAMissingKeyAreAtomic()
    {
        var cache = new ArrayCacheStore();
        Parallel.For(0, 1000, _ => cache.Increment("visits"));
        Assert.Equal(1000L, cache.Get("visits"));
        Assert.Null(cache.All()["visits"].ExpiresAt);
    }
}
