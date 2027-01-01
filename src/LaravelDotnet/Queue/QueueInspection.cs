namespace LaravelDotnet.Queue;

public interface IRawQueue
{
    object? PushRaw(string payload, string? queue = null, IReadOnlyDictionary<string, object?>? options = null);
}

public interface IQueueInspection
{
    long Size(string? queue = null);
    long PendingSize(string? queue = null);
    long DelayedSize(string? queue = null);
    long ReservedSize(string? queue = null);
    long TotalSize();
    long TotalPendingSize();
    long TotalDelayedSize();
    long TotalReservedSize();
    long? CreationTimeOfOldestPendingJob(string? queue = null);
    IReadOnlyList<InspectedJob> PendingJobs(string? queue = null);
    IReadOnlyList<InspectedJob> DelayedJobs(string? queue = null);
    IReadOnlyList<InspectedJob> ReservedJobs(string? queue = null);
    IReadOnlyList<InspectedJob> AllPendingJobs();
    IReadOnlyList<InspectedJob> AllDelayedJobs();
    IReadOnlyList<InspectedJob> AllReservedJobs();
}

public partial class DatabaseQueue : IQueueInspection, IRawQueue
{
    object? IRawQueue.PushRaw(string payload, string? queue, IReadOnlyDictionary<string, object?>? options) => PushRaw(payload, queue);
    public long? CreationTimeOfOldestPendingJob(string? queue = null)
    {
        using var command = database.CreateCommand(); command.Transaction = ActiveTransaction;
        command.CommandText = "SELECT MIN(available_at) FROM \"" + table.Replace("\"", "\"\"") + "\" WHERE queue = @queue AND reserved_at IS NULL AND available_at <= @now";
        var name = command.CreateParameter(); name.ParameterName = "@queue"; name.Value = GetQueue(queue); command.Parameters.Add(name);
        var now = command.CreateParameter(); now.ParameterName = "@now"; now.Value = time.GetUtcNow().ToUnixTimeSeconds(); command.Parameters.Add(now);
        var result = command.ExecuteScalar(); return result is null or DBNull ? null : Convert.ToInt64(result, System.Globalization.CultureInfo.InvariantCulture);
    }
}

public sealed partial class SyncQueue : IQueueInspection, IRawQueue, IQueueConsumer
{
    QueueJob? IQueueConsumer.Pop(string? queue) => null;
    IReadOnlyList<InspectedJob> IQueueInspection.PendingJobs(string? queue) => [];
    IReadOnlyList<InspectedJob> IQueueInspection.DelayedJobs(string? queue) => [];
    IReadOnlyList<InspectedJob> IQueueInspection.ReservedJobs(string? queue) => [];
    IReadOnlyList<InspectedJob> IQueueInspection.AllPendingJobs() => [];
    IReadOnlyList<InspectedJob> IQueueInspection.AllDelayedJobs() => [];
    IReadOnlyList<InspectedJob> IQueueInspection.AllReservedJobs() => [];
}
