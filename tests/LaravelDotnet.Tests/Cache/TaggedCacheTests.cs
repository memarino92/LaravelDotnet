using LaravelDotnet.Cache;
using Xunit;

namespace LaravelDotnet.Tests.Cache;

public class TaggedCacheTests
{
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
