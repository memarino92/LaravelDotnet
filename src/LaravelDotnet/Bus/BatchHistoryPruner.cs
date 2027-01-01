using System.Globalization;

namespace LaravelDotnet.Bus;

/// <summary>Finished-history pruning for repositories without unfinished/cancelled retention operations.</summary>
public interface IPrunableBatchHistory : IBatchRepository
{
    long Prune(DateTimeOffset before);
}

public sealed class BatchPruningOptions
{
    public double Hours { get; set; } = 24;
    public double? UnfinishedHours { get; set; }
    public double? CancelledHours { get; set; }
}

/// <summary>Applies the native batch-history retention phases using repository capabilities.</summary>
public sealed class BatchHistoryPruner(IBatchRepository repository, TimeProvider? clock = null)
{
    public int Prune(BatchPruningOptions options, TextWriter? output = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options); cancellationToken.ThrowIfCancellationRequested(); output ??= TextWriter.Null;
        var count = repository switch
        {
            IPrunableBatchRepository full => full.Prune(Cutoff(options.Hours)),
            IPrunableBatchHistory finished => finished.Prune(Cutoff(options.Hours)),
            _ => 0
        };
        output.WriteLine($"{count.ToString(CultureInfo.InvariantCulture)} entries deleted.");
        if (options.UnfinishedHours is { } unfinished)
        {
            cancellationToken.ThrowIfCancellationRequested();
            count = repository is IPrunableBatchRepository full ? full.PruneUnfinished(Cutoff(unfinished)) : 0;
            output.WriteLine($"{count.ToString(CultureInfo.InvariantCulture)} unfinished entries deleted.");
        }
        if (options.CancelledHours is { } cancelled)
        {
            cancellationToken.ThrowIfCancellationRequested();
            count = repository is IPrunableBatchRepository full ? full.PruneCancelled(Cutoff(cancelled)) : 0;
            output.WriteLine($"{count.ToString(CultureInfo.InvariantCulture)} cancelled entries deleted.");
        }
        return 0;
    }

    private DateTimeOffset Cutoff(double hours) => (clock ?? TimeProvider.System).GetUtcNow().AddHours(-hours);
}
