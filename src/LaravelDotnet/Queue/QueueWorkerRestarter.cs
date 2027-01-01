using LaravelDotnet.Cache;

namespace LaravelDotnet.Queue;

/// <summary>Publishes the shared timestamp observed by queue daemons after their current job.</summary>
public sealed class QueueWorkerRestarter(Worker worker, Func<string, long, bool> writeForever, TimeProvider? clock = null)
{
    public const string CacheKey = "illuminate:queue:restart";

    public QueueWorkerRestarter(Worker worker, CacheRepository cache, TimeProvider? clock = null)
        : this(worker, (key, timestamp) => cache.Put(key, timestamp), clock) { }

    public int Restart(TextWriter? output = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested(); output ??= TextWriter.Null;
        if (!worker.Restartable) { output.WriteLine("Queue restarting is currently disabled."); return 1; }
        writeForever(CacheKey, (clock ?? TimeProvider.System).GetUtcNow().ToUnixTimeSeconds());
        output.WriteLine("Broadcasting queue restart signal.");
        return 0;
    }
}
