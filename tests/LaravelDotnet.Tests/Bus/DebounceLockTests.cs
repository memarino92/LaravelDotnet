using LaravelDotnet.Bus;
using LaravelDotnet.Cache;
using LaravelDotnet.Queue;
using Xunit;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Tests.Bus;

public class DebounceLockTests
{
    [Fact]
    public void LastWriterWinsAndStaleReleaseCannotEraseTheCurrentToken()
    {
        var clock = new Clock(); var locks = new DebounceLock(new ArrayCacheStore(clock)); var job = new Command();
        var first = locks.Acquire(job); var second = locks.Acquire(job);
        Assert.NotEqual(first.Owner, second.Owner); Assert.Equal(40, second.Owner.Length);
        locks.Release(job, first.Owner); Assert.Equal(second.Owner, locks.GetCurrentOwner(job));
        locks.Release(job, second.Owner); Assert.Null(locks.GetCurrentOwner(job));
    }
    [Fact]
    public void MaxWaitForcesDispatchAndStartsANewWindow()
    {
        var clock = new Clock(); var locks = new DebounceLock(new ArrayCacheStore(clock)); var job = new Command();
        Assert.False(locks.Acquire(job).MaxWaitExceeded);
        clock.Now += TimeSpan.FromSeconds(9); Assert.False(locks.Acquire(job).MaxWaitExceeded);
        clock.Now += TimeSpan.FromSeconds(1); Assert.True(locks.Acquire(job).MaxWaitExceeded);
        Assert.False(locks.Acquire(job).MaxWaitExceeded);
        locks.ReleaseMaxWait(job); Assert.False(locks.Acquire(job).MaxWaitExceeded);
    }
    [Theory]
    [InlineData(1, 300)]
    [InlineData(40, 400)]
    public void OwnerExpiresAtTheNativeTtlBoundary(int seconds, int ttl)
    {
        var clock = new Clock(); var locks = new DebounceLock(new ArrayCacheStore(clock)); var job = new Command();
        var owner = locks.Acquire(job, seconds).Owner;
        clock.Now += TimeSpan.FromSeconds(ttl) - TimeSpan.FromTicks(1); Assert.Equal(owner, locks.GetCurrentOwner(job));
        clock.Now += TimeSpan.FromTicks(1); Assert.Null(locks.GetCurrentOwner(job));
    }
    [Fact]
    public void NativeOwnerExpiryAndMaxWaitObservationsMatch()
    {
        using var fixture = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "debounce-locks.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            var delay = row.GetProperty("delay").GetInt32(); int? wait = row.GetProperty("wait").ValueKind == System.Text.Json.JsonValueKind.Null ? null : row.GetProperty("wait").GetInt32();
            var clock = new Clock(); var locks = new DebounceLock(new ArrayCacheStore(clock)); var job = new PlainCommand(delay); var results = new List<object>();
            var first = locks.Acquire(job, null, wait); results.Add(first.MaxWaitExceeded); results.Add(first.Owner.Length);
            clock.Now += TimeSpan.FromSeconds(10); var second = locks.Acquire(job, null, wait);
            results.Add(second.MaxWaitExceeded); results.Add(first.Owner != second.Owner);
            locks.Release(job, first.Owner); results.Add(locks.GetCurrentOwner(job) == second.Owner);
            results.Add(locks.Acquire(job, null, wait).MaxWaitExceeded);
            clock.Now += TimeSpan.FromSeconds(Math.Max(delay * 10, 300)); results.Add(locks.GetCurrentOwner(job) is null);
            Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(row.GetProperty("results").GetRawText()), System.Text.Json.JsonSerializer.SerializeToNode(results)));
        }
    }
    [Theory]
    [InlineData("stale", 0, 1)]
    [InlineData("current", 1, 0)]
    [InlineData("expired", 1, 0)]
    public async Task QueuedHandlerSkipsSupersededOwnersAndFailsOpenForExpiredTokens(string kind, int handled, int skipped)
    {
        var clock = new Clock();
        using var root = new ServiceCollection().AddSingleton(new ArrayCacheStore(clock)).AddLaravelSyncQueue().BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider; Execution.Handled = 0;
        var locks = services.GetRequiredService<DebounceLock>(); var command = new Execution();
        command.DebounceOwner = locks.Acquire(command).Owner;
        if (kind == "stale") locks.Acquire(new Execution());
        if (kind == "expired") clock.Now += TimeSpan.FromSeconds(300);
        var events = 0;
        services.GetRequiredService<LaravelDotnet.Events.EventDispatcher>().Listen<LaravelDotnet.Queue.Events.JobDebounced>(value => { Assert.Same(command, value.Command); events++; });
        var job = new TestJob();
        await services.GetRequiredService<CallQueuedHandler>().CallAsync(job, new Snapshot(command));
        Assert.Equal(handled, Execution.Handled); Assert.Equal(skipped, events); Assert.True(job.IsDeleted);
    }
    private sealed class Execution : Queueable, IShouldQueue
    {
        public static int Handled;
        public void Handle() => Handled++;
    }
    private sealed class TestJob : QueueJob { }
    private sealed class Snapshot(object command) : IQueueCommandSnapshot
    {
        public Type CommandType => command.GetType(); public string Body => "test"; public object Restore() => command;
    }
    private sealed class PlainCommand(int delay) : Queueable { public int DebounceFor => delay; }
    [DebounceFor(5, 10)] private sealed class Command : Queueable { }
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
