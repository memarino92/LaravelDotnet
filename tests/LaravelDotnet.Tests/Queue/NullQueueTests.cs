using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Bus;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class NullQueueTests
{
    [Fact]
    public void NativeDiscardAndInspectionObservationsReplayWithoutCapturingResources()
    {
        using var root = new ServiceCollection().AddLaravelQueues(options => options.ConfigureConnection("disabled", "null")).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var queue = Assert.IsType<NullQueue>(scope.ServiceProvider.GetRequiredService<QueueManager>().Connection("disabled"));
        using var stream = new MemoryStream(); var command = new UncapturableCommand(stream); var hooks = 0;
        QueuePayloadHooks.Register((_, _, _) => { hooks++; throw new InvalidOperationException("A null queue created a payload."); });
        try
        {
            var observed = new Dictionary<string, object?>
            {
                ["connection"] = queue.ConnectionName, ["push"] = queue.Push(command, "q"), ["later"] = queue.Later(new object(), command, "q"),
                ["pushOn"] = queue.PushOn("q", command), ["laterOn"] = queue.LaterOn("q", new object(), command), ["raw"] = queue.PushRaw("{invalid", "q", new Dictionary<string, object?> { ["x"] = new object() }),
                ["bulk"] = null, ["pop"] = queue.Pop("q"), ["size"] = queue.Size(), ["pendingSize"] = queue.PendingSize(), ["delayedSize"] = queue.DelayedSize(), ["reservedSize"] = queue.ReservedSize(),
                ["totalSize"] = queue.TotalSize(), ["totalPendingSize"] = queue.TotalPendingSize(), ["totalDelayedSize"] = queue.TotalDelayedSize(), ["totalReservedSize"] = queue.TotalReservedSize(),
                ["creationTimeOfOldestPendingJob"] = queue.CreationTimeOfOldestPendingJob(), ["pendingJobs"] = queue.PendingJobs(), ["delayedJobs"] = queue.DelayedJobs(), ["reservedJobs"] = queue.ReservedJobs(),
                ["allPendingJobs"] = queue.AllPendingJobs(), ["allDelayedJobs"] = queue.AllDelayedJobs(), ["allReservedJobs"] = queue.AllReservedJobs(), ["payloadHooks"] = hooks
            };
            queue.Bulk([command, command], "q"); observed["payloadHooks"] = hooks; Assert.True(stream.CanRead);
            using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "null-queue.json")));
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(fixture.RootElement.GetProperty("observed").GetRawText()), JsonSerializer.SerializeToNode(observed)));
        }
        finally { QueuePayloadHooks.Register(null); }
    }

    [Fact]
    public async Task BuiltInDefaultDiscardsBusDispatchAndWorkerPollingIsEmpty()
    {
        using var root = new ServiceCollection().AddLaravelQueues(options => options.DefaultConnection = "null").BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var provider = scope.ServiceProvider; var manager = provider.GetRequiredService<QueueManager>(); var events = provider.GetRequiredService<EventDispatcher>();
        events.Listen<LaravelDotnet.Queue.Events.JobProcessing>(_ => throw new InvalidOperationException("A discarded job began processing."));
        using var stream = new MemoryStream(); Assert.Null(provider.GetRequiredService<BusDispatcher>().Dispatch(new UncapturableCommand(stream))); Assert.True(stream.CanRead);
        var queue = Assert.IsType<NullQueue>(manager.Connection()); Assert.Equal("null", queue.ConnectionName); Assert.Same(queue, manager.Connection());
        Assert.Null(await provider.GetRequiredService<Worker>().RunNextJobAsync("null", "default", new WorkerOptions { Sleep = 0 }));
        Assert.Null(new FailoverQueue(manager, events, ["null", "sync"]).Push(new UncapturableCommand(stream))); Assert.False(manager.Connected("sync"));
    }

    [Fact]
    public void CustomNullConnectorIsPreserved()
    {
        var configured = new NullQueue(); using var root = new ServiceCollection().AddLaravelQueues(options => options.AddConnector("null", (_, _) => configured)).AddLaravelQueues().BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); Assert.Same(configured, scope.ServiceProvider.GetRequiredService<QueueManager>().Connection("null"));
    }

    public sealed class UncapturableCommand(Stream resource) : IShouldQueue
    {
        public Stream Resource { get; } = resource;
        public bool ShouldBeEncrypted => throw new InvalidOperationException("A discarded command's encryption option was read.");
        public void Handle() => throw new InvalidOperationException("A null queue executed a command.");
    }
}
