using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LaravelDotnet.Bus;
using LaravelDotnet.Cache;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class SqsQueueIntegrationTests
{
    [Fact]
    public async Task DurableCommandRunsThroughRegisteredBusAndWorkerUsingActualSdkPipeline()
    {
        using var handler = new SqsQueueTests.ScriptedHandler(); using var client = SqsQueueTests.Client(handler); var observed = new List<string>();
        using var root = new ServiceCollection().AddSingleton(observed).AddLaravelSqsQueue(_ => client, _ => new RegisteredQueueCommandCodec().RegisterJson<Command>("command"), defaultQueue: "orders", prefix: "https://sqs.us-east-1.amazonaws.com/123").BuildServiceProvider(validateScopes: true);
        using (var producer = root.CreateScope())
        {
            handler.Replies.Enqueue("{\"MessageId\":\"sent-id\"}");
            Assert.Equal("sent-id", producer.ServiceProvider.GetRequiredService<BusDispatcher>().Dispatch(new Command { Value = "captured" }));
        }
        var sent = Assert.Single(handler.Requests); Assert.Equal("SendMessage", sent.Operation);
        var body = sent.Body["MessageBody"]!.GetValue<string>(); handler.Replies.Enqueue(Received(body)); handler.Replies.Enqueue("{}");
        using var consumer = root.CreateScope(); var job = await consumer.ServiceProvider.GetRequiredService<Worker>().RunNextJobAsync("sqs", "orders", new WorkerOptions { Sleep = 0 });
        Assert.IsType<SqsJob>(job); Assert.True(job.IsDeleted); Assert.False(job.HasFailed); Assert.Equal(1, job.Attempts); Assert.Equal(["captured"], observed);
        Assert.Equal(["SendMessage", "ReceiveMessage", "DeleteMessage"], handler.Requests.Select(request => request.Operation));
        Assert.Equal("receipt", handler.Requests[^1].Body["ReceiptHandle"]!.GetValue<string>()); Assert.Empty(handler.Replies);
    }

    [Fact]
    public async Task NamedFifoCallbackSeesOriginalPayloadAndOverflowRestoresInConsumerScope()
    {
        using var handler = new SqsQueueTests.ScriptedHandler(); using var client = SqsQueueTests.Client(handler); var trace = new List<string>();
        using var root = new ServiceCollection().AddSingleton(trace).AddScoped<ScopeIdentity>().AddScoped<Listener>()
            .AddLaravelSqsQueue(_ => client, _ => new RegisteredQueueCommandCodec().RegisterQueuedListener<Message, Listener>("listener"), defaultQueue: "orders.fifo", prefix: "https://sqs.us-east-1.amazonaws.com/123", overflow: new SqsOverflowOptions { Enabled = true, Always = true, DeleteAfterProcessing = true })
            .AddLaravelEvents(events => events.Listen<Message, Listener>()).BuildServiceProvider(validateScopes: true);
        root.GetRequiredService<QueueDeduplicatorRegistry>().Register("order-key", (services, state, payload, queue) =>
        {
            using var document = JsonDocument.Parse(payload); Assert.True(document.RootElement.TryGetProperty("data", out _)); Assert.Equal("orders.fifo", queue);
            return services.GetRequiredService<ScopeIdentity>().Id + ":" + state.GetProperty("Value").GetString();
        });
        string producerId;
        using (var producer = root.CreateScope())
        {
            producerId = producer.ServiceProvider.GetRequiredService<ScopeIdentity>().Id; handler.Replies.Enqueue("{\"MessageId\":\"listener-id\"}");
            producer.ServiceProvider.GetRequiredService<EventDispatcher>().DispatchEvent(new Message { Value = "order-42" });
        }
        var sent = Assert.Single(handler.Requests); Assert.Equal(producerId + ":order-42", sent.Body["MessageDeduplicationId"]!.GetValue<string>()); Assert.Equal("orders.fifo", sent.Body["MessageGroupId"]!.GetValue<string>());
        var pointerBody = sent.Body["MessageBody"]!.GetValue<string>(); using var pointerJson = JsonDocument.Parse(pointerBody); var pointer = pointerJson.RootElement.GetProperty("@pointer").GetString()!;
        Assert.StartsWith(SqsQueue.ExtendedPayloadCachePrefix, pointer); Assert.IsType<string>(root.GetRequiredService<CacheStoreRegistry>().Store().Get(pointer));
        handler.Replies.Enqueue(Received(pointerBody)); handler.Replies.Enqueue("{}");
        using var consumer = root.CreateScope(); var consumerId = consumer.ServiceProvider.GetRequiredService<ScopeIdentity>().Id;
        var job = await consumer.ServiceProvider.GetRequiredService<Worker>().RunNextJobAsync("sqs", "orders.fifo", new WorkerOptions { Sleep = 0 });
        Assert.NotNull(job); Assert.True(job.IsDeleted); Assert.False(job.HasFailed); Assert.Equal([consumerId + ":order-42"], trace); Assert.NotEqual(producerId, consumerId);
        Assert.Null(root.GetRequiredService<CacheStoreRegistry>().Store().Get(pointer)); Assert.Empty(handler.Replies);
    }

    private static string Received(string body) => JsonSerializer.Serialize(new { Messages = new[] { new { Body = body, MD5OfBody = Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(body))), ReceiptHandle = "receipt", MessageId = "received-id", Attributes = new Dictionary<string, string> { ["ApproximateReceiveCount"] = "1" } } } });
    public sealed class Command : IShouldQueue
    {
        public string Value { get; set; } = "";
        public async Task Handle(List<string> observed) { await Task.Yield(); observed.Add(Value); }
    }
    public sealed class Message { public string Value { get; set; } = ""; }
    public sealed class ScopeIdentity { public string Id { get; } = Guid.NewGuid().ToString("N"); }
    public sealed class Listener(ScopeIdentity identity, List<string> trace) : IShouldQueue, IEventListener<Message>
    {
        public QueueDeduplicator Deduplicator(Message message) => QueueDeduplicators.Named("order-key", new { message.Value });
        public object? Handle(Message message) { trace.Add(identity.Id + ":" + message.Value); return null; }
    }
}
