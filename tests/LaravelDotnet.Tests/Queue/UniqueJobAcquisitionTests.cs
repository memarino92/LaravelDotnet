using Xunit;
using LaravelDotnet.Bus;
using Microsoft.Extensions.DependencyInjection;
using LaravelDotnet.Cache;
using LaravelDotnet.Queue;

namespace LaravelDotnet.Tests.Queue;

public class UniqueJobAcquisitionTests
{
    [Fact]
    public void DuplicateAcquisitionPreservesOwnerAndStaleOwnerCannotReleaseReplacement()
    {
        var store = new ArrayCacheStore(); var locks = new UniqueLock(store);
        var first = new Command(); var duplicate = new Command();
        Assert.True(locks.Acquire(first)); Assert.NotEmpty(first.UniqueLockOwner);
        Assert.False(locks.Acquire(duplicate)); Assert.Empty(duplicate.UniqueLockOwner);
        locks.Release(first); Assert.True(locks.Acquire(duplicate));
        locks.Release(first); Assert.False(locks.Acquire(new Command()));
        locks.Release(duplicate); Assert.True(locks.Acquire(new Command()));
    }
    [Fact]
    public void SelectedStoreAndDisplayNameDetermineSharedIdentity()
    {
        var store = new ArrayCacheStore(); var selected = new ArrayCacheStore(); var locks = new UniqueLock(store);
        var first = new NamedCommand(selected); var second = new NamedCommand(selected);
        Assert.True(locks.Acquire(first)); Assert.False(locks.Acquire(second));
        Assert.True(locks.Acquire(new NamedCommand(store)));
        locks.Release(first); Assert.True(locks.Acquire(second));
    }
    [Theory]
    [InlineData("attribute", 5)]
    [InlineData("child", 2)]
    [InlineData("method", 3)]
    [InlineData("property", 4)]
    public void DurationPrecedenceExpiresExactlyAtBoundary(string kind, int seconds)
    {
        var clock = new Clock(); var locks = new UniqueLock(new ArrayCacheStore(clock));
        object Create() => kind switch { "child" => new ChildDuration(), "method" => new MethodDuration(), "property" => new PropertyDuration(), _ => new AttributeDuration() };
        var first = (Queueable)Create(); Assert.True(locks.Acquire(first));
        clock.Now += TimeSpan.FromSeconds(seconds) - TimeSpan.FromTicks(1);
        Assert.False(locks.Acquire(Create()));
        clock.Now += TimeSpan.FromTicks(1);
        var replacement = (Queueable)Create(); Assert.True(locks.Acquire(replacement));
        Assert.NotEqual(first.UniqueLockOwner, replacement.UniqueLockOwner);
        locks.Release(first); Assert.False(locks.Acquire(Create()));
    }
    [Fact]
    public void ZeroDurationNeverExpiresAndThrowingConfigurationKeepsExceptionIdentity()
    {
        var clock = new Clock(); var locks = new UniqueLock(new ArrayCacheStore(clock));
        Assert.True(locks.Acquire(new Command())); clock.Now += TimeSpan.FromDays(1000);
        Assert.False(locks.Acquire(new Command()));
        var error = new InvalidOperationException("configuration");
        Assert.Same(error, Record.Exception(() => locks.Acquire(new ThrowingCommand(error))));
    }
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }
    [UniqueFor(5)] private class AttributeDuration : Queueable { }
    private sealed class ChildDuration : AttributeDuration { public int UniqueFor => 2; }
    [UniqueFor(8)] private sealed class MethodDuration : Queueable { public int UniqueFor() => 3; }
    [UniqueFor(8)] private sealed class PropertyDuration : Queueable
    {
        [System.ComponentModel.DefaultValue(0)] public int UniqueFor { get; set; } = 4;
    }
    private sealed class ThrowingCommand(Exception error) : Queueable { public int UniqueFor() => throw error; }
    [Fact]
    public void NativeAcquisitionReleaseAndExpirySequencesMatch()
    {
        using var fixture = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "unique-job-locks.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            var duration = row.GetProperty("duration").GetInt32(); var clock = new Clock(); var locks = new UniqueLock(new ArrayCacheStore(clock));
            var first = new DurationCommand(duration); var second = new DurationCommand(duration); var results = new List<bool>();
            results.Add(locks.Acquire(first)); results.Add(first.UniqueLockOwner != "");
            results.Add(locks.Acquire(second)); results.Add(second.UniqueLockOwner == "");
            clock.Now += TimeSpan.FromSeconds(duration == 0 ? 1000 : duration);
            results.Add(locks.Acquire(second)); locks.Release(first);
            results.Add(locks.Acquire(new DurationCommand(duration))); locks.Release(second);
            results.Add(locks.Acquire(new DurationCommand(duration)));
            Assert.Equal(row.GetProperty("results").EnumerateArray().Select(value => value.GetBoolean()), results);
        }
    }
    [Fact]
    public void SyncQueueUsesTheSameOwnerAwareManagerToReleaseAcquiredJobs()
    {
        using var root = new ServiceCollection().AddLaravelSyncQueue().BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        var locks = services.GetRequiredService<UniqueLock>();
        Assert.Same(locks, services.GetRequiredService<IUniqueJobLock>());
        var job = new ExecutableCommand(); Assert.True(locks.Acquire(job));
        services.GetRequiredService<BusDispatcher>().Dispatch(job);
        Assert.True(locks.Acquire(new ExecutableCommand()));
    }
    private sealed class ExecutableCommand : Queueable, IShouldQueue, IShouldBeUnique
    {
        public void Handle() { }
    }
    private sealed class DurationCommand(int duration) : Queueable { public int UniqueFor => duration; public string UniqueId => "shared"; }
    private sealed class Command : Queueable { public string UniqueId => "shared"; }
    private sealed class NamedCommand(ArrayCacheStore store) : Queueable
    {
        public string DisplayName() => "display";
        public string UniqueId => "shared";
        public ArrayCacheStore UniqueVia() => store;
    }
}
