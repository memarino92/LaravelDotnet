using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class SqsQueueCodecTests
{
    [Fact]
    public void NamedCallbacksRetainCopiedStateAcrossFreshCodecAndConsumerRegistry()
    {
        var state = new Dictionary<string, string> { ["Value"] = "captured" }; var command = new Command(); command.WithDeduplicator(QueueDeduplicators.Named("key", state));
        var body = Codec().Capture(command).Body; state["Value"] = "changed"; var restored = Assert.IsType<Command>(Codec().Decode(body).Restore());
        using var services = new ServiceCollection().AddSingleton(new Identity("consumer")).AddSingleton<IQueueDeduplicatorRegistry>(new QueueDeduplicatorRegistry().Register("key", (provider, saved, payload, queue) => provider.GetRequiredService<Identity>().Value + ":" + saved.GetProperty("Value").GetString() + ":" + payload + ":" + queue)).BuildServiceProvider();
        using var handler = new SqsQueueTests.ScriptedHandler(); using var client = SqsQueueTests.Client(handler); var transport = new SqsQueue(client, "orders.fifo", services: services);
        Assert.Equal("consumer:captured:raw:orders.fifo", transport.GetQueueableOptions(restored, null, "raw")["MessageDeduplicationId"]); Assert.Empty(handler.Requests);
    }

    [Fact]
    public void JsonRejectsUnnamedDelegatesWhileCustomSchemasRetainTheirOwnRepresentation()
    {
        var command = new Command(); command.WithDeduplicator(new QueueDeduplicator((payload, queue) => payload + ":" + queue));
        Assert.Contains("QueueDeduplicators.Named", Assert.Throws<InvalidOperationException>(() => Codec().Capture(command)).Message);
        var custom = new RegisteredQueueCommandCodec().Register<Command>("custom", _ => JsonSerializer.SerializeToElement(new { }), _ =>
        { var restored = new Command(); restored.WithDeduplicator(new QueueDeduplicator((payload, queue) => payload + ":" + queue)); return restored; });
        Assert.Equal("raw:orders", Assert.IsType<Command>(custom.Decode(custom.Capture(command).Body).Restore()).Deduplicator!.DynamicInvoke("raw", "orders"));
    }

    [Fact]
    public void LegacyQueueableBodiesWithoutDeduplicatorStateStillRestore()
    {
        var codec = Codec(); var body = JsonNode.Parse(codec.Capture(new Command()).Body)!; Assert.True(body["queueable"]!.AsObject().Remove("Deduplicator"));
        Assert.Null(Assert.IsType<Command>(codec.Decode(body.ToJsonString()).Restore()).Deduplicator);
    }
    private static RegisteredQueueCommandCodec Codec() => new RegisteredQueueCommandCodec().RegisterJson<Command>("command");
    public sealed class Command : Queueable, IShouldQueue { public void Handle() { } }
    private sealed record Identity(string Value);
}
