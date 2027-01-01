using LaravelDotnet.Bus;

namespace LaravelDotnet.Queue.Failed;

public sealed class BatchFailedJobRetryOptions
{
    public IReadOnlyList<string?> Ids { get; set; } = [];
    public bool Isolated { get; set; }
    public int IsolationExitCode { get; set; }
}

/// <summary>Retries each failed job recorded on selected batches, with optional command isolation.</summary>
public sealed class BatchFailedJobRetrier(IBatchLookup batches, Func<string, CancellationToken, int> retry, IBatchRetryMutex? mutex = null)
{
    public int Retry(BatchFailedJobRetryOptions options, TextWriter? output = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options); ArgumentNullException.ThrowIfNull(options.Ids);
        cancellationToken.ThrowIfCancellationRequested(); output ??= TextWriter.Null;
        var ids = SelectedIds(options.Ids);
        using var lease = options.Isolated ? (mutex ?? throw new InvalidOperationException("Isolated batch retries require an IBatchRetryMutex.")).TryAcquire(string.Join(',', ids)) : null;
        if (options.Isolated && lease is null)
        {
            output.WriteLine("The [queue:retry-batch] command is already running.");
            return options.IsolationExitCode;
        }
        if (ids.Count > 0) output.WriteLine("Pushing failed batch jobs back onto the queue.");
        var exitCode = 0;
        foreach (var id in ids)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var batch = batches.Find(id);
            if (batch is null) { output.WriteLine($"Unable to find a batch with ID [{id}]."); exitCode = 1; continue; }
            if (batch.FailedJobIds.Length == 0) { output.WriteLine($"The batch with ID [{id}] does not contain any failed jobs."); exitCode = 1; continue; }
            output.WriteLine($"Pushing failed queue jobs of the batch [{id}] back onto the queue.");
            foreach (var failedId in batch.FailedJobIds)
            {
                cancellationToken.ThrowIfCancellationRequested(); output.Write($"  {failedId} ... ");
                // The pinned task renderer receives a boolean and compares it to
                // integer enum values; normal child returns render DONE.
                try { _ = retry(failedId, cancellationToken); output.WriteLine("DONE"); }
                catch { output.WriteLine("FAIL"); throw; }
            }
            output.WriteLine();
        }
        return exitCode;
    }

    private static List<string> SelectedIds(IReadOnlyList<string?> ids)
    {
        var result = new List<string>(); var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in ids) if (id is not null && seen.Add(id) && id is not ("" or "0")) result.Add(id);
        return result;
    }
}
