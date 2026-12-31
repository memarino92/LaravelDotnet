using System.Collections.Concurrent;
using System.Text;
using LaravelDotnet.Queue;

namespace LaravelDotnet.Bus;

/// <summary>Explicit process-local option snapshots for managed delegates; tokens are not durable across restarts.</summary>
public sealed class ManagedBatchOptionsSerializer : IBatchOptionsSerializer, IDisposable
{
    private readonly ConcurrentDictionary<string, IQueueCommandSnapshot> snapshots = new(StringComparer.Ordinal);
    public byte[] Serialize(IReadOnlyDictionary<string, object?> options)
    {
        var snapshot = new QueueCommandSerializer().Capture(options.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));
        var token = "managed-batch:" + Guid.NewGuid().ToString("N"); snapshots[token] = snapshot; return Encoding.ASCII.GetBytes(token);
    }
    public IReadOnlyDictionary<string, object?> Deserialize(ReadOnlySpan<byte> data) => snapshots.TryGetValue(Encoding.ASCII.GetString(data), out var snapshot)
        ? (IReadOnlyDictionary<string, object?>)snapshot.Restore() : throw new InvalidDataException("This process-local batch option snapshot is unavailable. Use durable option descriptors for batches that must survive a process restart.");
    public void Dispose() => snapshots.Clear();
}
