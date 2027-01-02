using LaravelDotnet.Queue;
using LaravelDotnet.Events;
using LaravelDotnet.Queue.Events;
using System.Transactions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

[Trait("RequiresBeanstalkd", "true")]
public sealed class BeanstalkdQueueIntegrationTests
{
    [Fact]
    public async Task TransactionCommitSnapshotsCommandsAndRollbackDoesNotPublish()
    {
        using var client = Client(); var name = "port-" + Guid.NewGuid().ToString("N"); var transactions = new QueueTransactions();
        var events = new EventDispatcher(); var order = new List<string>(); events.Listen<JobQueueing>(_ => order.Add("queueing")); events.Listen<JobQueued>(_ => order.Add("queued"));
        var queue = new BeanstalkdQueue(client, new() { DefaultQueue = name, AfterCommit = true }, Codec(), events: events, transactions: transactions);
        var command = new Command { Value = 10 };
        using (var transaction = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
        {
            Assert.Null(queue.PushCommand(command)); command.Value = 99; Assert.Empty(order); transaction.Complete();
        }
        await transactions.Completion; Assert.Equal(new[] { "queueing", "queued" }, order);
        var job = Assert.IsType<BeanstalkdJob>(queue.Pop());
        try { Assert.Equal(10, Assert.IsType<Command>(queue.RestoreCommand(job).Restore()).Value); } finally { job.Delete(); }
        using (var transaction = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled)) queue.PushCommand(new Command());
        await transactions.Completion; Assert.Equal(0, queue.Size()); Assert.Equal(2, order.Count);
    }

    [Fact]
    public void BulkDelaysNullDataAndForwardingKeepNativeQueueIdentity()
    {
        using var client = Client(); var target = "port-" + Guid.NewGuid().ToString("N");
        using var services = new ServiceCollection().AddSingleton(new QueueRoutes().Forward("source", target)).BuildServiceProvider();
        var settings = new BeanstalkdQueueOptions { DefaultQueue = "source" }; var queue = new BeanstalkdQueue(client, settings, Codec(), services);
        settings.DefaultQueue = "changed";
        Assert.Equal(target, queue.GetQueue((object?)null)); Assert.Equal(target, queue.GetQueue("0"));
        queue.Push("handler", null); var job = Assert.IsType<BeanstalkdJob>(queue.Pop());
        try { Assert.Equal(target, job.Queue); Assert.Null(job.Payload["data"]); } finally { job.Delete(); }
        queue.BulkCommands([new Command().WithDelay(30), new Command()]);
        Assert.Equal(1, queue.PendingSize()); Assert.Equal(1, queue.DelayedSize());
        job = Assert.IsType<BeanstalkdJob>(queue.Pop());
        job.Release(30); Assert.True(job.IsReleased);
        var released = client.StatsTube(new(target));
        Assert.Equal(0, released.Ready); Assert.Equal(2, released.Delayed); Assert.Equal(0, released.Reserved);
        job.Delete();
        // Beanstalkd exposes no browsing/clear capability. The owned server teardown removes the isolated delayed job.
        Assert.Empty(queue.DelayedJobs()); Assert.Equal(0, queue.TotalSize());
    }

    private static BeanstalkdClient Client()
    {
        var endpoint = Environment.GetEnvironmentVariable("LARAVELDOTNET_BEANSTALKD_ENDPOINT") ?? throw new InvalidOperationException("Run through the owned Beanstalkd test-server harness.");
        var separator = endpoint.LastIndexOf(':'); return new(endpoint[..separator], int.Parse(endpoint[(separator + 1)..], System.Globalization.CultureInfo.InvariantCulture));
    }
    [Fact]
    public async Task RealServerDurableWorkerReleaseBuryAndDelayedDelivery()
    {
        var endpoint = Environment.GetEnvironmentVariable("LARAVELDOTNET_BEANSTALKD_ENDPOINT") ?? throw new InvalidOperationException("Run through the owned Beanstalkd test-server harness.");
        var separator = endpoint.LastIndexOf(':'); var host = endpoint[..separator]; var port = int.Parse(endpoint[(separator + 1)..], System.Globalization.CultureInfo.InvariantCulture);
        using var producer = new BeanstalkdClient(host, port); using var consumer = new BeanstalkdClient(host, port);
        var name = "port-" + Guid.NewGuid().ToString("N"); var ids = new List<string>();
        using var services = new ServiceCollection().AddScoped<Trace>()
            .AddLaravelBeanstalkdQueue(_ => consumer, _ => Codec(), configuration: new() { DefaultQueue = name, BlockFor = 2 }).BuildServiceProvider();
        using var scope = services.CreateScope(); var provider = scope.ServiceProvider;
        var queue = (BeanstalkdQueue)provider.GetRequiredService<QueueManager>().Connection();
        var writer = new BeanstalkdQueue(producer, new() { DefaultQueue = name }, Codec());
        try
        {
            ids.Add(writer.PushCommand(new Command { Value = 10 })!);
            Assert.Equal(1, queue.PendingSize()); var job = Assert.IsType<BeanstalkdJob>(await queue.PopAsync());
            Assert.Equal(1, job.Attempts); Assert.Equal(1, queue.ReservedSize());
            await provider.GetRequiredService<Worker>().ProcessAsync("beanstalkd", job);
            Assert.Equal(new[] { 10 }, provider.GetRequiredService<Trace>().Values); Assert.True(job.IsDeleted); Assert.Equal(0, queue.Size());

            ids.Add(writer.Push("foo", new[] { "data" })!); job = Assert.IsType<BeanstalkdJob>(await queue.PopAsync()); var body = job.RawBody;
            job.Release(1); Assert.True(job.IsReleased);
            // A short delay can expire before stats arrive on a busy test host.
            // The long-delay case above verifies the delayed state independently.
            var released = consumer.StatsTube(new(name));
            Assert.Equal(1, released.Ready + released.Delayed); Assert.Equal(0, released.Reserved);
            job = Assert.IsType<BeanstalkdJob>(await queue.PopAsync()); Assert.Equal(2, job.Attempts); Assert.Equal(body, job.RawBody);
            job.Bury(); Assert.True(job.IsReleased); Assert.False(job.IsDeleted); Assert.Equal(0, queue.Size());
            Assert.Equal(1, consumer.StatsTube(new(name)).Buried); queue.DeleteMessage(name, job.Id); Assert.Equal(0, consumer.StatsTube(new(name)).Buried);

            ids.Add(writer.LaterCommand(1, new Command { Value = 20 })!);
            var delayed = consumer.StatsTube(new(name));
            Assert.Equal(1, delayed.Ready + delayed.Delayed); Assert.Equal(0, delayed.Reserved);
            job = Assert.IsType<BeanstalkdJob>(await queue.PopAsync()); Assert.Equal(1L, job.Backoff);
            await provider.GetRequiredService<Worker>().ProcessAsync("beanstalkd", job); Assert.Equal(new[] { 10, 20 }, provider.GetRequiredService<Trace>().Values);
            Assert.Equal(0, queue.Size());
        }
        finally
        {
            foreach (var id in ids) try { producer.Delete(new(id, "")); } catch (BeanstalkdException error) when (error.Response == "NOT_FOUND") { }
        }
    }
    private static RegisteredQueueCommandCodec Codec() => new RegisteredQueueCommandCodec().RegisterJson<Command>("command");
    public sealed class Command : Queueable, IShouldQueue { public int Value { get; set; } public void Handle(Trace trace) => trace.Values.Add(Value); }
    public sealed class Trace { public List<int> Values { get; } = []; }
}
