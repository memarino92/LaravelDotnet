using LaravelDotnet.Cache;
using Xunit;

namespace LaravelDotnet.Tests.Cache;

// Ported from Laravel tests/Cache/CacheRepositoryTest.php.
public class CacheRepositoryTests
{
    [Fact]
    public void CalculatesLifetimeFromNewlyLoadedValueOnlyOnAMiss()
    {
        var clock = new ManualClock();
        var cache = new CacheRepository(new(clock));
        var result = cache.RememberWithWarmth("foo", () => "bar", value =>
        {
            Assert.Equal("bar", value);
            return TimeSpan.FromSeconds(10);
        });
        Assert.Equal(((object?)"bar", false), result);
        Assert.Equal(((object?)"bar", true), cache.RememberWithWarmth("foo",
            () => throw new InvalidOperationException(), _ => throw new InvalidOperationException()));
        clock.Advance(TimeSpan.FromSeconds(10));
        Assert.True(cache.Missing("foo"));
        Assert.Throws<FormatException>(() => cache.Remember("foo", () => "new", _ => throw new FormatException()));
        Assert.True(cache.Missing("foo"));
    }

    [Fact]
    public void AbsoluteDeadlinesApplyToConditionalAndBulkWrites()
    {
        var clock = new ManualClock();
        var cache = new CacheRepository(new(clock));
        var deadline = clock.GetUtcNow().AddSeconds(61);
        var values = new Dictionary<string, object?> { ["a"] = 1, ["b"] = 2 };
        Assert.True(cache.AddUntil("k", "v", deadline));
        Assert.False(cache.AddUntil("k", "new", deadline));
        Assert.True(cache.PutManyUntil(values, deadline));
        clock.Advance(TimeSpan.FromSeconds(60));
        Assert.Equal("v", cache.Get("k"));
        Assert.Equal(2, cache.Get("b"));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(cache.Missing("k"));
        Assert.True(cache.Missing("a"));
        Assert.True(cache.Missing("b"));
        cache.Put("k", "keep");
        Assert.False(cache.AddUntil("k", "new", deadline));
        Assert.Equal("keep", cache.Get("k"));
        cache.PutMany(values);
        Assert.True(cache.PutManyUntil(values, deadline));
        Assert.True(cache.Missing("a"));
        Assert.True(cache.Missing("b"));
    }

    [Fact]
    public void BulkReadsApplyOneFallbackToMissingOrNullValues()
    {
        var cache = new CacheRepository(new());
        cache.Put("key1", 1);
        cache.Put("key2", null);
        var result = cache.GetMultiple(["key1", "key2", "key3", "key2"], 5);
        Assert.Equal(new[] { "key1", "key2", "key3" }, result.Keys);
        Assert.Equal(new object?[] { 1, 5, 5 }, result.Values);
    }

    [Fact]
    public void BulkWritesAcceptIteratorsAndDeleteReportsMissingKeys()
    {
        var cache = new CacheRepository(new());
        static IEnumerable<KeyValuePair<string, object?>> Values()
        {
            yield return new("foo", "earlier");
            yield return new("foo", "bar");
            yield return new("bar", "baz");
        }
        Assert.True(cache.SetMultiple(Values(), TimeSpan.FromSeconds(1)));
        Assert.Equal(new object?[] { "bar", "baz" }, cache.GetMultiple(["foo", "bar"]).Values);
        Assert.False(cache.DeleteMultiple(["missing", "foo", "bar"]));
        Assert.Empty(cache.Store.All());
    }

    [Fact]
    public void IndexerWritesUseTheConfiguredLifetimeAtTheTimeOfAssignment()
    {
        var clock = new ManualClock();
        var cache = new CacheRepository(new(clock));
        Assert.Equal(TimeSpan.FromHours(1), cache.DefaultCacheTime);
        cache["hour"] = "long";
        cache.DefaultCacheTime = TimeSpan.FromSeconds(10);
        Assert.Equal(TimeSpan.FromSeconds(10), cache.DefaultCacheTime);
        cache["seconds"] = "short";
        Assert.Equal("short", cache["seconds"]);
        clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Null(cache["seconds"]);
        Assert.Equal("long", cache["hour"]);
        cache.DefaultCacheTime = null;
        cache["forever"] = 1;
        clock.Advance(TimeSpan.FromDays(2));
        Assert.Null(cache["hour"]);
        Assert.Equal(1, cache["forever"]);
        cache.DefaultCacheTime = TimeSpan.Zero;
        cache["forever"] = 2;
        Assert.True(cache.Missing("forever"));
    }

    [Fact]
    public void ClearingTheStoreAndFlushingLocksActOnIndependentState()
    {
        var cache = new CacheRepository(new());
        cache.Put("one", 1);
        cache.Put("two", 2);
        var lease = cache.Store.Lock("one");
        Assert.True(lease.Acquire());
        Assert.True(cache.Clear());
        Assert.Empty(cache.Store.All());
        Assert.True(lease.IsOwnedByCurrentProcess());
        cache.Put("one", 3);
        Assert.True(cache.SupportsFlushingLocks);
        Assert.True(cache.FlushLocks());
        Assert.False(lease.IsLocked());
        Assert.Equal(3, cache.Get("one"));
    }

    [Fact]
    public async Task RunsCallbackUnderTheRequestedLeaseAndReleasesIt()
    {
        var cache = new CacheRepository(new());
        var result = await cache.WithoutOverlappingAsync("foo", _ =>
        {
            Assert.True(cache.Store.Lock("foo").IsOwnedBy("my-owner"));
            Assert.False(cache.Store.Lock("foo").Acquire());
            return Task.FromResult("bar");
        }, lockFor: TimeSpan.FromSeconds(30), waitFor: TimeSpan.FromSeconds(15), owner: "my-owner");
        Assert.Equal("bar", result);
        Assert.False(cache.Store.Lock("foo").IsLocked());
    }

    [Fact]
    public async Task SkipsCallbackWhenTheWaitExpires()
    {
        var cache = new CacheRepository(new());
        Assert.True(cache.Store.Lock("foo", TimeSpan.FromSeconds(10)).Acquire());
        var called = false;
        await Assert.ThrowsAsync<TimeoutException>(() => cache.WithoutOverlappingAsync("foo", _ =>
        {
            called = true;
            return Task.FromResult("bar");
        }, waitFor: TimeSpan.Zero));
        Assert.False(called);
    }

    [Fact]
    public void ReadsAndBulkDefaultsDistinguishNullFromFalse()
    {
        var cache = new CacheRepository(new());
        cache.PutMany(new Dictionary<string, object?> { ["foo"] = false, ["bar"] = null });
        Assert.True(cache.Has("foo"));
        Assert.True(cache.Missing("bar"));
        Assert.Equal(false, cache.GetOrElse("foo", () => throw new InvalidOperationException()));
        Assert.Equal(42, cache.GetOrElse("bar", () => 42));
        var values = cache.Many(new Dictionary<string, object?> { ["foo"] = true, ["bar"] = 1, ["baz"] = 2 });
        Assert.Equal(false, values["foo"]);
        Assert.Equal(1, values["bar"]);
        Assert.Equal(2, values["baz"]);
        Assert.Equal(false, cache.Pull("foo", true));
        Assert.Equal(true, cache.Pull("foo", true));
    }

    [Fact]
    public void NullLifetimeStoresForeverAndNonpositiveLifetimeRemoves()
    {
        var clock = new ManualClock();
        var cache = new CacheRepository(new(clock));
        Assert.True(cache.Put("foo", "old"));
        clock.Advance(TimeSpan.FromDays(3650));
        Assert.Equal("old", cache.Get("foo"));
        Assert.True(cache.Put("foo", "new", TimeSpan.Zero));
        Assert.True(cache.Missing("foo"));
        Assert.False(cache.Put("foo", "new", TimeSpan.FromSeconds(-1)));
        var deadline = clock.GetUtcNow().AddMilliseconds(100);
        Assert.True(cache.PutUntil("foo", "new", deadline));
        clock.Advance(TimeSpan.FromMilliseconds(999));
        Assert.Equal("new", cache.Get("foo"));
        clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.True(cache.Missing("foo"));
        cache.Put("foo", 10);
        Assert.True(cache.TouchUntil("foo", deadline));
        Assert.True(cache.Missing("foo"));
    }

    [Fact]
    public void RemovingMultipleKeysAttemptsEveryKeyEvenAfterAMiss()
    {
        var cache = new CacheRepository(new());
        var batch = new Dictionary<string, object?> { ["a"] = 1, ["b"] = 2 };
        Assert.True(cache.PutMany(batch));
        cache.Forget("a");
        Assert.False(cache.PutMany(batch, TimeSpan.Zero));
        Assert.True(cache.Missing("b"));
        Assert.True(cache.PutMany(batch, TimeSpan.FromSeconds(5)));
        Assert.True(cache.ForgetMany(["a", "b"]));
    }

    [Fact]
    public void AddPreservesExistingValuesAndTreatsNullAndExpiredEntriesAsMissing()
    {
        var clock = new ManualClock();
        var cache = new CacheRepository(new(clock));
        Assert.False(cache.Add("foo", 9, TimeSpan.Zero));
        cache.Put("foo", null);
        Assert.True(cache.Add("foo", 5, TimeSpan.FromSeconds(1)));
        Assert.False(cache.Add("foo", 8));
        Assert.Equal(5, cache.Get("foo"));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(cache.Add("foo", 8));
        var winners = Enumerable.Range(0, 64).AsParallel().Count(i => cache.Add("other", i));
        Assert.Equal(1, winners);
    }

    [Fact]
    public void RememberReportsHitsAndCachesSuccessfulCallbacks()
    {
        var clock = new ManualClock();
        var cache = new CacheRepository(new(clock));
        var ttl = TimeSpan.FromSeconds(1);
        Assert.Equal(((object?)"created", false), cache.RememberWithWarmth("foo", ttl, () => "created"));
        Assert.Equal(((object?)"created", true), cache.RememberWithWarmth("foo", ttl, () => throw new InvalidOperationException()));
        clock.Advance(ttl);
        Assert.Throws<InvalidOperationException>(() => cache.Remember("foo", ttl, () => throw new InvalidOperationException()));
        Assert.Equal(0, cache.RememberForever("foo", () => 0));
        clock.Advance(TimeSpan.FromDays(3650));
        Assert.Equal(0, cache.Remember("foo", ttl, () => 1));
    }
}
