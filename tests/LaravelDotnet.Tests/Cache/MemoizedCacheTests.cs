using LaravelDotnet.Cache;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Cache;

public class MemoizedCacheTests
{
    [Fact]
    public void DependencyInjectionSharesTheRepositoryAndResetsMemoizedValuesPerScope()
    {
        var store = new ArrayCacheStore();
        using var provider = new ServiceCollection().AddSingleton(store).AddLaravelCache().AddLaravelCache()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        var live = provider.GetRequiredService<CacheRepository>();
        Assert.Same(store, live.Store);
        live.Put("name", "Tim");
        using var first = provider.CreateScope();
        var memo = first.ServiceProvider.GetRequiredService<MemoizedCacheStore>();
        Assert.Same(memo, first.ServiceProvider.GetRequiredService<MemoizedCacheStore>());
        Assert.Equal("Tim", memo.Get("name"));
        live.Put("name", "Taylor");
        using var next = provider.CreateScope();
        Assert.Same(live, next.ServiceProvider.GetRequiredService<CacheRepository>());
        Assert.Equal("Taylor", next.ServiceProvider.GetRequiredService<MemoizedCacheStore>().Get("name"));
        Assert.Equal("Tim", memo.Get("name"));
    }

    [Fact]
    public void MemoizedStoresShareAndRestoreUnderlyingLeases()
    {
        var live = new CacheRepository(new());
        var memo = live.CreateMemoizedStore();
        var lease = live.Store.Lock("foo", TimeSpan.FromSeconds(10));
        Assert.True(lease.Acquire());
        Assert.False(memo.Lock("foo").Acquire());
        var restored = memo.RestoreLock("foo", lease.Owner);
        Assert.Equal(lease.Owner, restored.Owner);
        Assert.True(restored.Release());
        Assert.True(memo.Lock("foo", owner: "new-owner").Acquire());
        memo.Put("foo", "cached");
        Assert.Equal("cached", memo.Get("foo"));
        live.Put("foo", "updated");
        Assert.True(memo.SupportsFlushingLocks);
        Assert.True(memo.FlushLocks());
        Assert.False(lease.IsLocked());
        Assert.Equal("cached", memo.Get("foo"));
        Assert.Equal("updated", live.Get("foo"));
    }

    [Fact]
    public void WritesInvalidateAffectedKeysWhileClearingInvalidatesAllKeys()
    {
        var live = new CacheRepository(new());
        var memo = live.CreateMemoizedStore();
        memo.PutMany(new Dictionary<string, object?> { ["name.0"] = "Tim", ["name.1"] = "Taylor" });
        Assert.Equal(new[] { "Tim", "Taylor" }, memo.GetMultiple(["name.0", "name.1"]).Values);
        live.Put("name.1", "unseen");
        memo.PutMany(new Dictionary<string, object?> { ["name.0"] = "MacDonald" }, TimeSpan.FromMinutes(1));
        Assert.Equal(new[] { "MacDonald", "Taylor" }, memo.GetMultiple(["name.0", "name.1"]).Values);
        memo.Put("name.1", "Otwell");
        Assert.Equal("Otwell", memo.Get("name.1"));
        Assert.Equal("Otwell", live.Get("name.1"));
        Assert.True(memo.Forget("name.0"));
        Assert.Null(memo.Get("name.0"));
        Assert.True(memo.Clear());
        Assert.Null(memo.Get("name.1"));
        Assert.Empty(live.Store.All());
    }

    [Fact]
    public void CountersAndTouchInvalidatePreviousReads()
    {
        var clock = new ManualClock();
        var live = new CacheRepository(new(clock));
        var memo = live.CreateMemoizedStore();
        memo.Put("count", 1L);
        Assert.Equal(1L, memo.Get("count"));
        Assert.Equal(2L, memo.Increment("count"));
        Assert.Equal(2L, memo.Get("count"));
        Assert.Equal(1L, memo.Decrement("count"));
        Assert.Equal(1L, memo.Get("count"));
        live.Put("count", 3L);
        Assert.True(memo.Touch("count", TimeSpan.FromSeconds(5)));
        Assert.Equal(3L, memo.Get("count"));
        clock.Advance(TimeSpan.FromSeconds(5));
        Assert.True(live.Missing("count"));
    }

    [Fact]
    public void MemoizesSingleReadsIncludingMissesWithinOneInstance()
    {
        var live = new CacheRepository(new());
        var memo = live.CreateMemoizedStore();
        live.Put("name", "Tim");
        Assert.Equal("Tim", memo.Get("name"));
        Assert.Null(memo.Get("missing"));
        live.Put("name", "Taylor");
        live.Put("missing", "present");
        Assert.Equal("Tim", memo.Get("name"));
        Assert.Equal("fallback", memo.Get("missing", "fallback"));
        Assert.Equal("Taylor", live.CreateMemoizedStore().Get("name"));
    }

    [Fact]
    public void BulkReadsMixMemoizedValuesMissesAndNewKeysInRequestOrder()
    {
        var live = new CacheRepository(new());
        var memo = live.CreateMemoizedStore();
        live.Put("name.0", "Tim");
        Assert.Equal(new object?[] { "Tim", null }, memo.GetMultiple(["name.0", "name.1"]).Values);
        live.Put("name.0", "changed");
        live.Put("name.1", "Taylor");
        live.Put("name.2", "Abigail");
        var result = memo.GetMultiple(["name.1", "name.2", "name.0"], "missing");
        Assert.Equal(new[] { "name.1", "name.2", "name.0" }, result.Keys);
        Assert.Equal(new[] { "missing", "Abigail", "Tim" }, result.Values);
        Assert.Equal("Abigail", memo.Get("name.2"));
        Assert.Null(memo.Get("name.1"));
    }
}
