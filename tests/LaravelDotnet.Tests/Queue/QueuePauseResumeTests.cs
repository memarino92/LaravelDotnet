using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using LaravelDotnet.Cache;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class QueuePauseResumeTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-pause-resume.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalPauseAssertionsReplay(string source, string expected)
    {
        var clock = new Clock(); var repository = new CacheRepository(new ArrayCacheStore(clock));
        using var services = new ServiceCollection().AddSingleton(new CacheStoreRegistry(repository)).BuildServiceProvider(); var events = new EventDispatcher(); var manager = new QueueManager(services, new QueueManagerOptions { DefaultConnection = "redis" }, events);
        var assertions = new List<object?[]>(); void Bool(bool value) => assertions.Add([value ? "true" : "false", value]); void Same(object? value) => assertions.Add(["same", value]);
        void Instance<T>(object? value) { Assert.IsType<T>(value); assertions.Add(["instance", typeof(T).Name]); }
        switch (source)
        {
            case "testPauseQueueWithConnection": manager.Pause("redis", "default"); Bool(manager.IsPaused("redis", "default")); break;
            case "testPauseQueueWithTTL": manager.PauseFor("redis", "default", 30); Bool(manager.IsPaused("redis", "default")); clock.Now = clock.Now.AddMinutes(1); Bool(manager.IsPaused("redis", "default")); break;
            case "testPauseQueueIndefinitely": manager.Pause("redis", "default"); Bool(manager.IsPaused("redis", "default")); clock.Now = clock.Now.AddYears(1); Bool(manager.IsPaused("redis", "default")); break;
            case "testResumeQueue": manager.Pause("redis", "default"); Bool(manager.IsPaused("redis", "default")); manager.Resume("redis", "default"); Bool(manager.IsPaused("redis", "default")); break;
            case "testPausingQueueOnOneConnectionDoesNotAffectAnother": manager.Pause("redis", "default"); Bool(manager.IsPaused("redis", "default")); Bool(manager.IsPaused("database", "default")); break;
            case "testPausingDifferentQueuesOnSameConnection": manager.Pause("redis", "emails"); manager.Pause("redis", "notifications"); foreach (var name in new[] { "emails", "notifications", "default" }) Bool(manager.IsPaused("redis", name)); break;
            case "testResumingOnlyAffectsSpecificQueue": manager.Pause("redis", "emails"); manager.Pause("redis", "notifications"); manager.Resume("redis", "emails"); Bool(manager.IsPaused("redis", "emails")); Bool(manager.IsPaused("redis", "notifications")); break;
            case "testPauseDispatchesQueuePausedEvent": case "testPauseForDispatchesQueuePausedEventWithTTL":
                QueuePaused? paused = null; events.Listen<QueuePaused>(value => paused = value);
                if (source == "testPauseDispatchesQueuePausedEvent") manager.Pause("redis", "default"); else manager.PauseFor("redis", "emails", 60);
                Instance<QueuePaused>(paused); Same(paused!.Connection); Same(paused.Queue); if (paused.Ttl is null) assertions.Add(["null", true]); else Same(paused.Ttl); break;
            case "testResumeDispatchesQueueResumedEvent":
                QueueResumed? resumed = null; events.Listen<QueueResumed>(value => resumed = value); manager.Resume("database", "notifications"); Instance<QueueResumed>(resumed); Same(resumed!.Connection); Same(resumed.Queue); break;
            case "testGetPausedQueues": Same(manager.GetPausedQueues("redis", ["default", "emails"])); manager.Pause("redis", "emails"); manager.Pause("redis", "notifications"); Same(manager.GetPausedQueues("redis", ["default", "emails", "notifications"])); break;
            case "testPauseAllPausesEveryQueueAndResumeAllResumesThem":
                manager.PauseAll(); Bool(manager.IsPaused("redis", "default")); Bool(manager.IsPaused("database", "emails")); Same(manager.GetPausedQueues("redis", ["default", "emails"])); manager.ResumeAll(); Bool(manager.IsPaused("redis", "default")); Same(manager.GetPausedQueues("redis", ["default", "emails"])); break;
            case "testPauseChecksDoNotBatchTheGlobalKeyWithQueueKeys": Bool(manager.IsPaused("redis", "default")); Same(manager.GetPausedQueues("redis", ["default"])); manager.PauseAll(); Bool(manager.IsPaused("redis", "default")); Same(manager.GetPausedQueues("redis", ["default"])); break;
            case "testPauseAllDispatchesQueuesPausedEvent": QueuesPaused? all = null; events.Listen<QueuesPaused>(value => all = value); manager.PauseAll(); Instance<QueuesPaused>(all); break;
            case "testParsingQueueString": foreach (var argument in new[] { "", "emails", "database:notifications", "redis:foo:bar" }) { var parsed = manager.ParseQueue(argument); Same(new[] { parsed.Connection, parsed.Queue }); } break;
            case "testEnumsAreAccepted": manager.Pause(Connection.Redis, QueueName.Emails); Bool(manager.IsPaused("redis", "emails")); manager.Resume(Connection.Redis, QueueName.Emails); Bool(manager.IsPaused("redis", "emails")); manager.PauseFor(Connection.Redis, QueueName.Emails, 30); Bool(manager.IsPaused("redis", "emails")); break;
            case "testEnumsAreAcceptedWhenCheckingIfAQueueIsPaused": Bool(manager.IsPaused(Connection.Redis, QueueName.Emails)); manager.Pause("redis", "emails"); Bool(manager.IsPaused(Connection.Redis, QueueName.Emails)); break;
            default: throw new InvalidOperationException(source);
        }
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(assertions)), source); Assert.False(manager.Connected());
    }
    [Fact]
    public void GlobalResumePreservesIndividualPausesAndInputOrderIncludingDuplicates()
    {
        using var services = new ServiceCollection().AddLaravelQueues().BuildServiceProvider(validateScopes: true); using var first = services.CreateScope(); using var second = services.CreateScope();
        var manager = first.ServiceProvider.GetRequiredService<QueueManager>(); var other = second.ServiceProvider.GetRequiredService<QueueManager>(); var globalEvents = 0;
        first.ServiceProvider.GetRequiredService<EventDispatcher>().Listen<QueuesResumed>(_ => globalEvents++);
        manager.Pause("database", "emails"); manager.PauseAll(); Assert.True(other.IsPaused("unconfigured", "unknown")); manager.ResumeAll();
        Assert.Equal(1, globalEvents); Assert.True(other.IsPaused("database", "emails")); Assert.False(other.IsPaused("database", "default")); Assert.Equal(new[] { "emails", "emails" }, manager.GetPausedQueues("database", ["default", "emails", "emails"]));
    }
    [Fact]
    public void ExpiryUsesNativeWholeSecondRulesAndCacheKeys()
    {
        var clock = new Clock(); var repository = new CacheRepository(new ArrayCacheStore(clock)); using var services = new ServiceCollection().AddSingleton(new CacheStoreRegistry(repository)).BuildServiceProvider(); var manager = new QueueManager(services);
        manager.PauseFor("database", "fraction", 1.9); clock.Now = clock.Now.AddSeconds(1); Assert.False(manager.IsPaused("database", "fraction"));
        manager.PauseFor("database", "interval", TimeSpan.FromMilliseconds(1500)); clock.Now = clock.Now.AddSeconds(1); Assert.True(manager.IsPaused("database", "interval")); clock.Now = clock.Now.AddSeconds(1); Assert.False(manager.IsPaused("database", "interval"));
        manager.PauseFor("database", "date", clock.Now.AddMilliseconds(500)); clock.Now = clock.Now.AddSeconds(1); Assert.False(manager.IsPaused("database", "date"));
        manager.Pause("database", "zero"); Assert.True(repository.Has("illuminate:queue:paused:database:zero")); manager.PauseFor("database", "zero", 0); Assert.False(manager.IsPaused("database", "zero"));
        manager.PauseAll(); Assert.True(repository.Has("illuminate:queues:paused"));
    }
    private enum Connection { [JsonStringEnumMemberName("redis")] Redis }
    [Fact]
    public void ParserBoundaryObservationsPreserveEmptyConnectionWhitespaceAndPhpZeroSemantics()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var manager = new QueueManager(services, new QueueManagerOptions { DefaultConnection = "redis" });
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-pause-resume.json")));
        foreach (var row in fixture.RootElement.GetProperty("parsing").EnumerateArray())
        { var parsed = manager.ParseQueue(row.GetProperty("argument").GetString()!); Assert.Equal(row.GetProperty("result").EnumerateArray().Select(value => value.GetString()), new[] { parsed.Connection, parsed.Queue }); }
    }
    [Fact]
    public void PauseOperationsFollowDefaultCacheStoreSelection()
    {
        var registry = new CacheStoreRegistry(new CacheRepository(new ArrayCacheStore())).Register("alternate", new CacheRepository(new ArrayCacheStore()));
        using var services = new ServiceCollection().AddSingleton(registry).BuildServiceProvider(); var manager = new QueueManager(services);
        manager.Pause("database", "emails"); registry.DefaultStore = "alternate"; Assert.False(manager.IsPaused("database", "emails")); manager.Pause("database", "emails");
        registry.DefaultStore = "array"; manager.Resume("database", "emails"); Assert.False(manager.IsPaused("database", "emails")); registry.DefaultStore = "alternate"; Assert.True(manager.IsPaused("database", "emails"));
    }
    private enum QueueName { [JsonStringEnumMemberName("emails")] Emails }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026,1,1,0,0,0,TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
}
