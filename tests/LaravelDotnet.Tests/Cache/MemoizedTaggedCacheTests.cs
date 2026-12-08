using LaravelDotnet.Cache;
using Xunit;

namespace LaravelDotnet.Tests.Cache;

public class MemoizedTaggedCacheTests
{
    [Fact]
    public void LazyDefaultsRunOnlyForMissingValuesAndAreNeverMemoized()
    {
        var cache = new CacheRepository(new());
        var view = cache.CreateMemoizedStore().Tags("foo");
        view.Put("present", false);
        var calls = 0;
        var result = view.GetMultipleOrElse(["missing", "present", "missing"], () => { calls++; return "fallback"; });
        Assert.Equal(new object?[] { "fallback", false }, result.Values);
        Assert.Equal(1, calls);
        Assert.Null(view.GetMultiple(["missing"])["missing"]);
        Assert.Equal(false, view.GetOrElse("present", () => throw new InvalidOperationException()));
        Assert.Equal("second", view.GetOrElse("missing", () => "second"));
        Assert.Null(view.Get("missing"));
    }

    private enum Entry { [System.Text.Json.Serialization.JsonStringEnumMemberName("name")] Name }

    [Fact]
    public void MemoizedEnumKeysShareBackingNamesWithLiveTaggedEntries()
    {
        var cache = new CacheRepository(new());
        var live = cache.Tags("foo");
        var memo = cache.CreateMemoizedStore().Tags("foo");
        live.Put(Entry.Name, "Tim", TimeSpan.FromMinutes(1));
        Assert.Equal("Tim", memo.Get(Entry.Name));
        live.Put("name", "Taylor");
        Assert.Equal("Tim", memo.GetMultiple(new[] { Entry.Name })["name"]);
        Assert.False(memo.Add(Entry.Name, 5));
        Assert.Equal("Taylor", memo.Get("name"));
        Assert.True(memo.Put(Entry.Name, 1));
        Assert.Equal(2L, memo.Increment(Entry.Name));
        Assert.Equal(1L, memo.Decrement(Entry.Name));
        Assert.True(memo.Touch(Entry.Name, TimeSpan.FromSeconds(1)));
        Assert.True(memo.Forget(Entry.Name));
        Assert.Null(live.Get("name"));
    }

    [Fact]
    public void TagFlushInvalidatesOverlappingNamespacesAndRefreshesTaggedMemoization()
    {
        var live = new CacheRepository(new());
        var memo = live.CreateMemoizedStore();
        var foo = memo.Tags("foo");
        var both = memo.Tags("foo", "bar");
        var other = memo.Tags("other");
        both.Put("name", "Taylor");
        other.Put("name", "before");
        memo.Put("name", "plain");
        Assert.Equal("Taylor", both.Get("name"));
        Assert.Equal("before", other.Get("name"));
        Assert.Equal("plain", memo.Get("name"));
        live.Tags("other").Put("name", "after");
        live.Put("name", "latest");
        Assert.True(foo.Flush());
        Assert.Null(both.Get("name"));
        Assert.Equal("after", other.Get("name"));
        Assert.Equal("plain", memo.Get("name"));
        Assert.True(foo.Clear());
        Assert.Empty(live.Store.All());
        Assert.Null(memo.Get("name"));
        Assert.Null(other.Get("name"));
    }

    [Fact]
    public void MutationsInvalidateMemoizedValuesIncludingFailedConditionalWrites()
    {
        var cache = new CacheRepository(new());
        var live = cache.Tags("foo");
        var memo = cache.CreateMemoizedStore().Tags("foo");
        live.Put("name", "Tim");
        Assert.Equal("Tim", memo.Get("name"));
        memo.Put("name", "Taylor");
        Assert.Equal("Taylor", memo.Get("name"));
        live.Put("name", "Abigail");
        Assert.True(memo.Touch("name", TimeSpan.FromMinutes(1)));
        Assert.Equal("Abigail", memo.Get("name"));
        live.Put("name", "Jess");
        Assert.False(memo.Add("name", "Adam"));
        Assert.Equal("Jess", memo.Get("name"));
        Assert.True(memo.Forget("name"));
        Assert.Null(memo.Get("name"));
    }

    [Fact]
    public void BatchAndCounterWritesUseTheSameNamespaceAsLiveReads()
    {
        var cache = new CacheRepository(new());
        var memo = cache.CreateMemoizedStore().Tags("foo");
        Assert.Null(memo.Get("count"));
        Assert.True(memo.PutMany(new Dictionary<string, object?> { ["count"] = 1L, ["other"] = "value" }));
        Assert.Equal(1L, memo.Get("count"));
        Assert.Equal(2L, memo.Increment("count"));
        Assert.Equal(2L, memo.Get("count"));
        Assert.Equal(1L, memo.Decrement("count"));
        Assert.Equal(1L, cache.Tags("foo").Get("count"));
        Assert.Equal("value", cache.Tags("foo").Get("other"));
        Assert.Null(cache.Get("count"));
    }

    [Fact]
    public void MemoizesWithinEachTagSetAndRefreshesAfterTagInvalidation()
    {
        var cache = new CacheRepository(new());
        var memo = cache.CreateMemoizedStore();
        var view = memo.Tags("foo", "bar");
        Assert.Same(view, memo.Tags(["foo", "bar"]));
        cache.Tags("foo", "bar").Put("name", "Tim");
        Assert.Equal("Tim", view.Get("name"));
        cache.Tags("foo", "bar").Put("name", "Taylor");
        Assert.Equal("Tim", view.Get("name"));
        Assert.Null(memo.Tags("bar", "foo").Get("name"));
        cache.Tags("bar").Clear();
        Assert.Null(view.Get("name"));
    }

    [Fact]
    public void BulkReadsPreserveKeysAndApplyDefaultsPerCall()
    {
        var cache = new CacheRepository(new());
        var memo = cache.CreateMemoizedStore().Tags("foo");
        cache.Tags("foo").Put("0", "cached");
        Assert.Equal("cached", memo.Get("0"));
        cache.Tags("foo").Put("1", "new");
        var result = memo.GetMultiple(["1", "0", "2"], "first");
        Assert.Equal(new[] { "1", "0", "2" }, result.Keys);
        Assert.Equal(new[] { "new", "cached", "first" }, result.Values);
        Assert.Equal("second", memo.Many(new Dictionary<string, object?> { ["2"] = "second" })["2"]);
    }
}
