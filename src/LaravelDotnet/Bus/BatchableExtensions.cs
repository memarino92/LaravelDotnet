using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Bus;

public interface IBatchLookup { Batch? Find(string batchId); }
public interface IBatchable
{
    string? BatchId { get; set; }
    BatchFake? FakeBatch { get; set; }
}

public static class BatchableExtensions
{
    public static T WithBatchId<T>(this T command, string batchId) where T : IBatchable
    { ArgumentNullException.ThrowIfNull(batchId); command.BatchId = batchId; return command; }
    public static Batch? Batch(this IBatchable command, IServiceProvider? services = null)
    {
        if (command.FakeBatch is { } fake) return fake;
        if (command.BatchId is null or "" or "0") return null;
        if (services is null) throw new InvalidOperationException("Looking up a batch ID requires a service provider with IBatchLookup.");
        return services.GetRequiredService<IBatchLookup>().Find(command.BatchId);
    }
    public static bool Batching(this IBatchable command, IServiceProvider? services = null) => command.Batch(services) is { } batch && !batch.Finished() && !batch.Cancelled();
    public static (T Command, BatchFake Batch) WithFakeBatch<T>(this T command, string id = "", string name = "", long totalJobs = 0,
        long pendingJobs = 0, long failedJobs = 0, IEnumerable<string>? failedJobIds = null, IReadOnlyDictionary<string, object?>? options = null,
        DateTimeOffset? createdAt = null, DateTimeOffset? cancelledAt = null, DateTimeOffset? finishedAt = null, TimeProvider? clock = null) where T : IBatchable
    {
        ArgumentNullException.ThrowIfNull(id);
        var batch = new BatchFake(id is "" or "0" ? Guid.NewGuid().ToString() : id, name, totalJobs, pendingJobs, failedJobs, failedJobIds, options, createdAt, cancelledAt, finishedAt, clock);
        command.FakeBatch = batch; return (command, batch);
    }
}
