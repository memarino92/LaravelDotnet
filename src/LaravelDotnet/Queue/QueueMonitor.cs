using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Events;

namespace LaravelDotnet.Queue;

/// <summary>Transport monitoring metrics, including unavailable optional counts.</summary>
public interface IQueueMonitoringMetrics
{
    long Size(string? queue = null);
    long? PendingSize(string? queue = null);
    long? DelayedSize(string? queue = null);
    long? ReservedSize(string? queue = null);
    long? CreationTimeOfOldestPendingJob(string? queue = null);
}

public sealed record QueueMonitorEntry(
    [property: JsonPropertyName("connection")] string Connection,
    [property: JsonPropertyName("queue")] string Queue,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("pending")] long? Pending,
    [property: JsonPropertyName("delayed")] long? Delayed,
    [property: JsonPropertyName("reserved")] long? Reserved,
    [property: JsonPropertyName("oldest_pending")] long? OldestPending,
    [property: JsonPropertyName("status")] string Status);

/// <summary>Reads transport metrics, displays the snapshot, then publishes queue-busy events.</summary>
public sealed class QueueMonitor(Func<string, IQueue> connection, Func<string> defaultConnection, EventDispatcher events, TimeProvider? clock = null)
{
    public QueueMonitor(QueueManager manager, EventDispatcher events, TimeProvider? clock = null)
        : this(name => manager.Connection(name), manager.GetDefaultDriver, events, clock) { }

    public IReadOnlyList<QueueMonitorEntry> Inspect(string queues, long maximum = 1000, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(queues); cancellationToken.ThrowIfCancellationRequested();
        var rows = new List<QueueMonitorEntry>();
        foreach (var selection in queues.Split(','))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var separator = selection.IndexOf(':');
            var name = separator < 0 ? defaultConnection() : selection[..separator];
            var queue = separator < 0 ? selection : selection[(separator + 1)..];
            long? Read(string metric)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var transport = connection(name);
                if (transport is IQueueMonitoringMetrics optional) return metric switch
                {
                    "size" => optional.Size(queue), "pending" => optional.PendingSize(queue), "delayed" => optional.DelayedSize(queue),
                    "reserved" => optional.ReservedSize(queue), _ => optional.CreationTimeOfOldestPendingJob(queue)
                };
                if (transport is IQueueInspection inspection) return metric switch
                {
                    "size" => inspection.Size(queue), "pending" => inspection.PendingSize(queue), "delayed" => inspection.DelayedSize(queue),
                    "reserved" => inspection.ReservedSize(queue), _ => inspection.CreationTimeOfOldestPendingJob(queue)
                };
                throw new NotSupportedException($"Queue monitoring is not supported on [{transport.GetType().Name}].");
            }
            var size = Read("size")!.Value; var pending = Read("pending"); var delayed = Read("delayed"); var reserved = Read("reserved"); var oldest = Read("oldest");
            rows.Add(new(name, queue, size, pending, delayed, reserved, oldest, size >= maximum ? "ALERT" : "OK"));
        }
        return rows;
    }

    public int Run(string queues, long maximum = 1000, bool json = false, TextWriter? output = null, CancellationToken cancellationToken = default)
    {
        var rows = Inspect(queues, maximum, cancellationToken); output ??= TextWriter.Null;
        cancellationToken.ThrowIfCancellationRequested();
        if (json) output.WriteLine(JsonSerializer.Serialize(rows));
        else
        {
            output.WriteLine(); output.WriteLine("Queue name  Size / Status");
            foreach (var row in rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                output.WriteLine($"[{row.Connection}] {row.Queue}  [{row.Size.ToString(CultureInfo.InvariantCulture)}] {row.Status}");
                output.WriteLine($"Pending jobs  {Count(row.Pending)}"); output.WriteLine($"Delayed jobs  {Count(row.Delayed)}");
                output.WriteLine($"Reserved jobs  {Count(row.Reserved)}"); output.WriteLine($"Oldest pending job  {Age(row.OldestPending)}"); output.WriteLine();
            }
            output.WriteLine();
        }
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (row.Status == "ALERT") events.DispatchEvent(new Events.QueueBusy(row.Connection, row.Queue, row.Size));
        }
        return 0;
    }

    private static string Count(long? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "N/A";

    private string Age(long? timestamp)
    {
        if (timestamp is null or 0) return "N/A";
        var date = DateTimeOffset.FromUnixTimeSeconds(timestamp.Value); var now = (clock ?? TimeProvider.System).GetUtcNow();
        var start = date < now ? date : now; var end = date < now ? now : date;
        var years = end.Year - start.Year; if (OverflowMonths(start, years * 12) > end) years--;
        var months = (end.Year - start.Year) * 12 + end.Month - start.Month; if (OverflowMonths(start, months) > end) months--;
        var seconds = (long)(end - start).TotalSeconds;
        var (count, unit) = years > 0 ? ((long)years, "year") : months > 0 ? ((long)months, "month") : seconds >= 604800 ? (seconds / 604800, "week") :
            seconds >= 86400 ? (seconds / 86400, "day") : seconds >= 3600 ? (seconds / 3600, "hour") : seconds >= 60 ? (seconds / 60, "minute") : (seconds, "second");
        return $"{count.ToString(CultureInfo.InvariantCulture)} {unit}{(count == 1 ? "" : "s")} {(date > now ? "from now" : "ago")}";
    }

    private static DateTimeOffset OverflowMonths(DateTimeOffset date, int months) => date.AddDays(1 - date.Day).AddMonths(months).AddDays(date.Day - 1);
}
