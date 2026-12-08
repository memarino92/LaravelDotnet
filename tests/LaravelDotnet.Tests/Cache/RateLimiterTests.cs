using LaravelDotnet.Cache;
using Xunit;

namespace LaravelDotnet.Tests.Cache;

// Laravel tests/Cache/CacheRateLimiterTest.php.
public class RateLimiterTests
{
    [Fact]
    public void HitsShareAFixedWindowAndRemainingStaysNonnegative()
    {
        var clock = new ManualClock();
        var cache = new CacheRepository(new(clock));
        var limiter = new RateLimiter(cache);
        Assert.Equal(1, limiter.Hit("key", 10));
        clock.Advance(TimeSpan.FromSeconds(4));
        Assert.Equal(6, limiter.Increment("key", 60, 5));
        Assert.Equal(6, limiter.AvailableIn("key"));
        Assert.True(limiter.TooManyAttempts("key", 3));
        Assert.Equal(0, limiter.Remaining("key", 3));
        Assert.Equal(1, limiter.Decrement("key", 60, 5));
        Assert.Equal(2, limiter.Remaining("key", 3));
        clock.Advance(TimeSpan.FromSeconds(6));
        Assert.False(limiter.TooManyAttempts("key", 1));
        Assert.Equal(0, limiter.Attempts("key"));
        Assert.Equal(0, limiter.AvailableIn("key"));
        Assert.Equal(-5, limiter.Decrement("key", amount: 5));
    }

    [Fact]
    public void RepairPermanentZeroCounterAndClearStaleCounters()
    {
        var clock = new ManualClock();
        var cache = new CacheRepository(new(clock));
        var limiter = new RateLimiter(cache);
        cache.Put("key", 0);
        Assert.Equal(2, limiter.Increment("key", 60, 2));
        clock.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(0, limiter.Attempts("key"));
        cache.Put("key", 1);
        Assert.False(limiter.TooManyAttempts("key", 1));
        Assert.True(cache.Missing("key"));
        limiter.Hit("key");
        Assert.True(limiter.ResetAttempts("key"));
        Assert.True(cache.Has("key:timer"));
        limiter.Clear("key");
        Assert.True(cache.Missing("key:timer"));
    }

    [Fact]
    public void CallbacksPreserveFalseyResultsAndOnlyCountCompletedAttempts()
    {
        var limiter = new RateLimiter(new(new()));
        object?[] outputs = [null, false, 0, "", Array.Empty<string>()];
        Assert.Throws<InvalidOperationException>(() => limiter.Attempt("key", 5, () => throw new InvalidOperationException()));
        foreach (var output in outputs)
            Assert.Equal(output ?? true, limiter.Attempt("key", 5, () => output));
        Assert.Equal(false, limiter.Attempt("key", 5, () => throw new InvalidOperationException()));
        Assert.Equal(5, limiter.Attempts("key"));
    }

    [Theory]
    [InlineData("jôhn", "john")]
    [InlineData("john'doe", "john&#039;doe")]
    [InlineData("½ & Ω 🙂", "&frac12; a O 🙂")]
    public void LimitKeysUsePhpEntityNamesExactlyOnce(string key, string cleaned)
    {
        var cache = new CacheRepository(new());
        var limiter = new RateLimiter(cache);
        Assert.Equal(cleaned, RateLimiter.CleanRateLimiterKey(key));
        limiter.Hit(key);
        Assert.Equal(1L, cache.Get(cleaned));
        Assert.True(limiter.TooManyAttempts(key, 1));
        limiter.Clear(key);
        Assert.True(cache.Missing(cleaned));
        Assert.True(cache.Missing(cleaned + ":timer"));
    }
}
