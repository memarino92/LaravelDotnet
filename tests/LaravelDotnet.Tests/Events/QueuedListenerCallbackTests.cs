using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Events;

public class QueuedListenerCallbackTests
{
    [Fact]
    public void ComplementaryFixturesCoverEveryPinnedUnitMethodOnce()
    {
        using var baseline = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-listeners.json")));
        using var callbacks = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-listener-callbacks.json")));
        var remaining = baseline.RootElement.GetProperty("remainingMethods").EnumerateArray().Select(value => value.GetString()).ToArray();
        Assert.Equal(remaining, callbacks.RootElement.GetProperty("selectedMethods").EnumerateArray().Select(value => value.GetString()));
        var covered = baseline.RootElement.GetProperty("cases").EnumerateArray().Select(row => row.GetProperty("source").GetString()).Where(name => name != "testListenersCanBeQueuedOptionally").Concat(remaining).ToArray();
        Assert.Equal(33, callbacks.RootElement.GetProperty("totalUnitMethods").GetInt32()); Assert.Equal(33, covered.Length); Assert.Equal(33, covered.Distinct().Count());
        Assert.Equal("b034c704fe79dc7f4149c221076faffa99af09ac7c23526462ae2676faf15431", callbacks.RootElement.GetProperty("sourceSha256").GetString());
    }

    [Theory]
    [InlineData("testQueuePropagateDeduplicationIdMethod")]
    [InlineData("testQueuePropagateDeduplicatorMethodOverDeduplicationIdMethod")]
    [InlineData("testQueuePropagateMiddleware")]
    public void OriginalAssertionsReplay(string source)
    {
        object?[][] observations;
        if (source == "testQueuePropagateMiddleware")
        {
            using var root = Services<MiddlewareListener>(out var queue).BuildServiceProvider();
            Dispatch(root); var command = Assert.IsType<QueuedEventListener<Message, MiddlewareListener>>(queue.Command);
            var stage = Assert.IsType<Stage>(Assert.Single(command.GetMiddleware()));
            observations = [["true", stage.A == "foo" && stage.B == "bar"]];
        }
        else
        {
            var factory = source.Contains("Over", StringComparison.Ordinal);
            using var root = (factory ? Services<FactoryListener>(out var queue) : Services<IdListener>(out queue)).BuildServiceProvider();
            Dispatch(root); var callback = Assert.IsAssignableFrom<Delegate>(((Queueable)queue.Command!).Deduplicator);
            observations = [["instanceOf", true], ["true", Equals(callback.DynamicInvoke("payload", "queue"), factory ? "deduplicator-method" : "deduplication-id-method")]];
        }
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-listener-callbacks.json")));
        var row = Assert.Single(fixture.RootElement.GetProperty("cases").EnumerateArray(), row => row.GetProperty("source").GetString() == source);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("assertions").GetRawText()), JsonSerializer.SerializeToNode(observations)));
    }

    [Fact]
    public void NamedCallbackRetainsProducerStateAcrossFreshCodecAndUsesConsumerServices()
    {
        using var producer = Services<NamedListener>(out var queue).BuildServiceProvider(); Dispatch(producer);
        var codec = new RegisteredQueueCommandCodec().RegisterQueuedListener<Message, NamedListener>("listener");
        var body = codec.Capture(queue.Command!).Body;
        var restored = Assert.IsType<QueuedEventListener<Message, NamedListener>>(new RegisteredQueueCommandCodec().RegisterQueuedListener<Message, NamedListener>("listener").Decode(body).Restore());
        using var consumer = new ServiceCollection().AddSingleton(new Identity("consumer"))
            .AddSingleton<IQueueDeduplicatorRegistry>(new QueueDeduplicatorRegistry().Register("event-key", (services, state, payload, name) => services.GetRequiredService<Identity>().Value + ":" + state.GetProperty("Value").GetString() + ":" + payload + ":" + name)).BuildServiceProvider();
        Assert.Equal("consumer:foo:raw:orders", restored.GetDeduplicator(consumer)!.DynamicInvoke("raw", "orders"));
    }

    [Fact]
    public void DurableJsonRejectsUnnamedCallbacksRatherThanDroppingThem()
    {
        using var producer = Services<FactoryListener>(out var queue).BuildServiceProvider(); Dispatch(producer);
        var codec = new RegisteredQueueCommandCodec().RegisterQueuedListener<Message, FactoryListener>("listener");
        Assert.Contains("QueueDeduplicators.Named", Assert.Throws<InvalidOperationException>(() => codec.Capture(queue.Command!)).Message);
    }

    [Fact]
    public void FactoryRunsOnceAtDispatchAndManagedSnapshotPreservesCapturedState()
    {
        var trace = new List<string>();
        using var producer = Services<CapturingListener>(out var queue).AddSingleton(trace).BuildServiceProvider(); Dispatch(producer);
        Assert.Equal(["factory:foo"], trace);
        var snapshot = new QueueCommandSerializer().Capture(queue.Command!);
        var restored = Assert.IsType<QueuedEventListener<Message, CapturingListener>>(snapshot.Restore());
        restored.Event.A = "changed";
        Assert.Equal("foo:raw:orders", restored.Deduplicator!.DynamicInvoke("raw", "orders"));
        Assert.Equal(["factory:foo"], trace);
    }

    [Fact]
    public void NullFactorySuppressesFallback()
    {
        using var producer = Services<NullFactoryListener>(out var queue).BuildServiceProvider(); Dispatch(producer);
        Assert.Null(((Queueable)queue.Command!).Deduplicator);
    }

    [Fact]
    public void FallbackIsRestoredWithoutExecutingAtCaptureAndUsesTransportArguments()
    {
        using var producer = Services<IdListener>(out var queue).BuildServiceProvider(); Dispatch(producer);
        var codec = new RegisteredQueueCommandCodec().RegisterQueuedListener<Message, IdListener>("listener");
        var body = codec.Capture(queue.Command!).Body;
        var restored = Assert.IsType<QueuedEventListener<Message, IdListener>>(new RegisteredQueueCommandCodec().RegisterQueuedListener<Message, IdListener>("listener").Decode(body).Restore());
        using var consumer = new ServiceCollection().AddTransient<IdListener>().BuildServiceProvider();
        Assert.Equal("deduplication-id-method", restored.GetDeduplicator(consumer)!.DynamicInvoke("payload", "queue"));
    }

    [Fact]
    public void MiddlewareMethodPrecedesConfiguredStages()
    {
        using var producer = Services<MergedMiddlewareListener>(out var queue).BuildServiceProvider(); Dispatch(producer);
        var command = Assert.IsType<QueuedEventListener<Message, MergedMiddlewareListener>>(queue.Command);
        Assert.Equal([new Stage("foo", "bar"), new Stage("configured", "stage")], command.GetMiddleware().Cast<Stage>());
    }

    private static ServiceCollection Services<T>(out RecordingQueue queue) where T : class, IEventListener<Message>
    {
        queue = new RecordingQueue(); var recording = queue;
        var services = new ServiceCollection(); services.AddTransient<T>();
        services.AddLaravelQueues(options => { options.AddConnection("recording", _ => recording); options.DefaultConnection = "recording"; });
        services.AddLaravelEvents(events => events.Listen<Message, T>()); return services;
    }
    private static void Dispatch(IServiceProvider services) => services.GetRequiredService<EventDispatcher>().DispatchEvent(new Message { A = "foo", B = "bar" });
    public sealed class Message { public string A { get; set; } = ""; public string B { get; set; } = ""; }
    public record Stage(string A, string B);
    public record Identity(string Value);
    public class IdListener : IShouldQueue, IEventListener<Message>
    {
        public object? Handle(Message message) => null;
        public string DeduplicationId(string payload, string? queue) { Assert.Equal("payload", payload); Assert.Equal("queue", queue); return "deduplication-id-method"; }
    }
    public sealed class FactoryListener : IdListener { public QueueDeduplicator Deduplicator(Message message) => (payload, queue) => "deduplicator-method"; }
    public sealed class NullFactoryListener : IdListener { public QueueDeduplicator? Deduplicator(Message message) => null; }
    public sealed class CapturingListener(List<string> trace) : IdListener
    {
        public QueueDeduplicator Deduplicator(Message message)
        {
            trace.Add("factory:" + message.A); var value = message.A;
            return (payload, queue) => value + ":" + payload + ":" + queue;
        }
    }
    public sealed class NamedListener : IShouldQueue, IEventListener<Message>
    {
        public object? Handle(Message message) => null;
        public QueueDeduplicator Deduplicator(Message message) => QueueDeduplicators.Named("event-key", new { Value = message.A });
    }
    public sealed class MiddlewareListener : IShouldQueue, IEventListener<Message>
    {
        public object? Handle(Message message) => null;
        public IEnumerable<object?> Middleware(Message message) => [new Stage(message.A, message.B)];
    }
    public class ConfiguredMiddlewareListener : IShouldQueue, IEventListener<Message>
    {
        public object? Handle(Message message) => null;
        public object[] Middleware { get; } = [new Stage("configured", "stage")];
    }
    public sealed class MergedMiddlewareListener : ConfiguredMiddlewareListener
    {
        public new IEnumerable<object?> Middleware(Message message) => [new Stage(message.A, message.B)];
    }
    private sealed class RecordingQueue : IQueue
    {
        public object? Command { get; private set; }
        public object? Push(object command, string? queue = null) { Command = command; return "queued"; }
        public object? Later(object delay, object command, string? queue = null) => Push(command, queue);
        public void Bulk(IReadOnlyList<object> commands, string? queue = null) { foreach (var command in commands) Push(command, queue); }
    }
}
