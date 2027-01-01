using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class QueueManagerReferenceTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-manager.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalManagerAssertionsReplay(string source, string expected)
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var events = new EventDispatcher(services); var options = new QueueManagerOptions();
        options.ConfigureConnection("sync", "sync").ConfigureConnection("foo", "bar"); options.DefaultConnection = source == "testNullConnectionCanBeResolved" ? "null" : source == "testCreatePayloadUsingDoesNotResolveTheDefaultConnection" ? "cloud" : "sync";
        var manager = new QueueManager(services, options, events); foreach (var driver in new[] { "sync", "bar", "null" }) manager.AddConnector(driver, (provider, _) => new SyncQueue(provider));
        var assertions = new List<object?[]>(); void Same(object? value) => assertions.Add(["same", value]); void Bool(bool value) => assertions.Add([value ? "true" : "false", value]);
        switch (source)
        {
            case "testDefaultConnectionCanBeResolved": case "testOtherConnectionCanBeResolved": case "testNullConnectionCanBeResolved": case "testEnumConnectionCanBeResolved":
                object name = source switch { "testOtherConnectionCanBeResolved" => "foo", "testNullConnectionCanBeResolved" => "null", "testEnumConnectionCanBeResolved" => ConnectionName.Sync, _ => "sync" };
                var queue = Assert.IsType<SyncQueue>(manager.Connection(name)); assertions.Add(["instance", nameof(SyncQueue)]); Same(queue.ConnectionName); Assert.Same(services, queue.Services); Same(new { container = true }); break;
            case "testEnumConnectionCanBeChecked": Bool(manager.Connected(ConnectionName.Sync)); manager.Connection(ConnectionName.Sync); Bool(manager.Connected(ConnectionName.Sync)); break;
            case "testSetDefaultDriverAcceptsBackedEnum": manager.SetDefaultDriver(ConnectionName.Sync); Same(manager.GetDefaultDriver()); break;
            case "testWhenJobRunsLongerThan":
                var called = false; manager.WhenJobRunsLongerThan(1000, (_, _) => called = true); events.DispatchEvent(new LaravelDotnet.Queue.Events.JobAttempted("sync", new FakeJob(), Duration: 500)); Bool(called); events.DispatchEvent(new LaravelDotnet.Queue.Events.JobAttempted("sync", new FakeJob(), Duration: 1500)); Bool(called); break;
            case "testCreatePayloadUsingDoesNotResolveTheDefaultConnection":
                manager.CreatePayloadUsing((_, _, _) => new Dictionary<string, object?> { ["foo"] = "bar" });
                try { Bool(manager.Connected("cloud")); using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var observed = new DatabaseQueue(db); observed.CreateRepository(); observed.Push("observe"); Same(new Dictionary<string, object?> { ["foo"] = observed.PendingJobs().Single().Payload.GetProperty("foo").GetString() }); } finally { manager.CreatePayloadUsing(null); }
                break;
            default: throw new InvalidOperationException(source);
        }
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(assertions)), source);
    }
    [Fact]
    public void ConnectionsAreLazyCachedRetryFailuresAndDetectRecursiveFactories()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var attempts = 0;
        var options = new QueueManagerOptions().ConfigureConnection("sync", "retry").ConfigureConnection("recursive", "recursive"); var manager = new QueueManager(services, options);
        manager.AddConnector("retry", (provider, _) => { if (++attempts == 1) throw new InvalidOperationException("first"); return new SyncQueue(provider); });
        Assert.False(manager.Connected()); Assert.Throws<InvalidOperationException>(() => manager.Connection()); Assert.False(manager.Connected()); var queue = manager.Connection(); Assert.Same(queue, manager.Connection("0")); Assert.Equal(2, attempts);
        manager.AddConnector("recursive", (_, _) => manager.Connection("recursive")); Assert.Throws<InvalidOperationException>(() => manager.Connection("recursive")); Assert.False(manager.Connected("recursive"));
        Assert.Throws<InvalidOperationException>(() => manager.Connection("missing"));
    }
    [Fact]
    public void DurationMonitoringUsesStrictMillisecondThresholdAndIgnoresMissingDuration()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var events = new EventDispatcher(); var manager = new QueueManager(services, events: events); var calls = new List<(QueueJob Job, double Duration)>();
        manager.WhenJobRunsLongerThan(TimeSpan.FromSeconds(1), (job, duration) => calls.Add((job, duration))); var job = new FakeJob();
        foreach (var duration in new double?[] { null, 1000, 1000.5, 2000 }) events.DispatchEvent(new LaravelDotnet.Queue.Events.JobAttempted("sync", job, Duration: duration));
        Assert.Equal(new[] { 1000.5, 2000 }, calls.Select(value => value.Duration)); Assert.All(calls, value => Assert.Same(job, value.Job)); Assert.False(manager.Connected());
    }
    private enum ConnectionName { [JsonStringEnumMemberName("sync")] Sync }
}
