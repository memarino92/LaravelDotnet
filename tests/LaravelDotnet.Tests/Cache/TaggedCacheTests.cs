using LaravelDotnet.Cache;
using Xunit;

namespace LaravelDotnet.Tests.Cache;

public class TaggedCacheTests
{
    private enum FruitKey
    {
        [System.Text.Json.Serialization.JsonStringEnumMemberName("a")] Apple,
        [System.Text.Json.Serialization.JsonStringEnumMemberName("e")] Empty,
        [System.Text.Json.Serialization.JsonStringEnumMemberName("b")] Banana
    }

    [Fact]
    public void EnumKeysUseTheirBackingValuesForReadsWritesAndCounters()
    {
        var tagged = new CacheRepository(new()).Tags("fruit");
        tagged.Put(FruitKey.Apple, "apple");
        tagged.Put("b", "banana");
        FruitKey[] keys = [FruitKey.Apple, FruitKey.Empty, FruitKey.Banana];
        var result = tagged.Many(keys);
        Assert.Equal(new[] { "a", "e", "b" }, result.Keys);
        Assert.Equal(new object?[] { "apple", null, "banana" }, result.Values);
        Assert.Equal(547, tagged.GetMultiple(keys, 547)["e"]);
        tagged.Put(FruitKey.Apple, 5);
        Assert.Equal(6, tagged.Increment(FruitKey.Apple));
        Assert.Equal(5, tagged.Decrement(FruitKey.Apple));
        Assert.Equal(5L, tagged.Get("a"));
        tagged.Put(DayOfWeek.Friday, "fri");
        Assert.Equal("fri", tagged.Get("5"));
    }

    [Fact]
    public void BulkReadsRetainRequestedKeysAndUseDefaultsWithinTheSelectedTags()
    {
        var cache = new CacheRepository(new());
        var fruit = cache.Tags("fruit");
        fruit.Put("a", "apple");
        fruit.Put("b", "banana");
        fruit.Put("c", "orange");
        string[] keys = ["a", "e", "b", "d", "c"];
        var values = fruit.Many(keys);
        Assert.Equal(keys, values.Keys);
        Assert.Equal(new object?[] { "apple", null, "banana", null, "orange" }, values.Values);
        var defaults = new Dictionary<string, object?>
        {
            ["a"] = 147, ["e"] = 547, ["b"] = "hello world!", ["x"] = "hello world!", ["d"] = null, ["c"] = null
        };
        Assert.Equal(new object?[] { "apple", 547, "banana", "hello world!", null, "orange" }, fruit.Many(defaults).Values);
        var colors = cache.Tags("fruit", "color");
        colors.Put("a", "red");
        colors.Put("e", "blue");
        colors.Put("d", "yellow");
        Assert.Equal(new object?[] { "red", "blue", 547, "yellow", 547 }, colors.GetMultiple(keys, 547).Values);
    }

    [Theory]
    [InlineData(false, 5, 6, 7, 10, 8, 1, 10)]
    [InlineData(true, 50, 49, 48, 45, 47, -1, -10)]
    public void CountersUseTheCurrentTagNamespace(bool decrement, long initial, long first, long second,
        long third, long fourth, long missing, long missingByTen)
    {
        var cache = new CacheRepository(new());
        var tagged = cache.Tags("bop");
        long Change(string key, long amount = 1) => decrement ? tagged.Decrement(key, amount) : tagged.Increment(key, amount);
        tagged.Put("foo", initial, TimeSpan.FromSeconds(10));
        Assert.Equal(first, Change("foo"));
        Assert.Equal(second, Change("foo"));
        Assert.Equal(third, Change("foo", 3));
        Assert.Equal(fourth, Change("foo", -2));
        Assert.Equal(missing, Change("x"));
        Assert.Equal(missingByTen, Change("y", 10));
        Assert.Equal(fourth, cache.Tags("bop").Get("foo"));
        Assert.Null(cache.Get("foo"));
        cache.Tags("bop").Clear();
        Assert.Null(tagged.Get("foo"));
        Assert.Equal(missing, Change("foo"));
    }

    [Fact]
    public void ClearingOneTagInvalidatesAllOverlappingNamespaces()
    {
        var cache = new CacheRepository(new());
        var first = cache.Tags("bop", "zap");
        var second = cache.Tags("bam", "pow");
        first.Put("foo", "bar", TimeSpan.FromSeconds(10));
        second.Put("foo", "other");
        cache.Put("foo", "plain");
        Assert.Equal("bar", cache.Tags("bop", "zap").Get("foo"));
        Assert.Null(cache.Tags("zap", "bop").Get("foo"));
        Assert.True(cache.Tags("zap").Clear());
        Assert.Null(first.Get("foo"));
        Assert.Equal("other", second.Get("foo"));
        Assert.Equal("plain", cache.Get("foo"));
    }

    [Fact]
    public void SingleTagSupportsAbsoluteExpiration()
    {
        var clock = new ManualClock();
        var cache = new CacheRepository(new(clock));
        cache.Tags("bop").PutUntil("foo", "bar", clock.GetUtcNow().AddMinutes(10));
        Assert.Equal("bar", cache.Tags("bop").Get("foo"));
        clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Null(cache.Tags("bop").Get("foo"));
    }
}
