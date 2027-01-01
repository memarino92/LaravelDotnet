using System.Globalization;
using LaravelDotnet.Support;

namespace LaravelDotnet.Queue.Failed;

public sealed class FailedJobFlushOptions
{
    public double? Hours { get; set; }
    public string? Queue { get; set; }
    public bool Prohibited { get; set; }
}

/// <summary>Application/CLI maintenance operations over the configured failed-job provider.</summary>
public sealed class FailedJobMaintenance(IFailedJobProvider failures, TimeProvider? clock = null)
{
    public int Forget(IEnumerable<object?> ids, TextWriter? output = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids); cancellationToken.ThrowIfCancellationRequested(); output ??= TextWriter.Null;
        var missing = false;
        using var iterator = ids.GetEnumerator();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested(); if (!iterator.MoveNext()) break;
            cancellationToken.ThrowIfCancellationRequested(); var id = iterator.Current; var label = DataString.Read(id, false) ?? "";
            if (failures.Forget(id)) output.WriteLine($"Failed job [{label}] deleted successfully.");
            else { output.WriteLine($"No failed job matches the ID [{label}]."); missing = true; }
        }
        return missing ? 1 : 0;
    }

    public int Flush(FailedJobFlushOptions options, TextWriter? output = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options); cancellationToken.ThrowIfCancellationRequested(); output ??= TextWriter.Null;
        if (options.Prohibited) { output.WriteLine("This command is prohibited from running in this environment."); return 0; }
        var retention = options.Hours; var queue = options.Queue;
        failures.Flush(retention, queue);
        var hours = retention?.ToString(CultureInfo.InvariantCulture);
        var hasHours = retention is not null and not 0; var hasQueue = Arr.Truthy(queue);
        output.WriteLine((hasHours, hasQueue) switch
        {
            (true, true) => $"All jobs on the [{queue}] queue that failed more than {hours} hours ago have been deleted successfully.",
            (true, false) => $"All jobs that failed more than {hours} hours ago have been deleted successfully.",
            (false, true) => $"All failed jobs on the [{queue}] queue have been deleted successfully.",
            _ => "All failed jobs deleted successfully."
        });
        return 0;
    }

    public int Prune(double hours = 24, TextWriter? output = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested(); output ??= TextWriter.Null;
        if (failures is not IPrunableFailedJobProvider prunable)
        {
            output.WriteLine($"The [{failures.GetType().Name}] failed job storage driver does not support pruning.");
            return 1;
        }
        var count = prunable.Prune((clock ?? TimeProvider.System).GetUtcNow().AddHours(-hours));
        output.WriteLine($"{count.ToString(CultureInfo.InvariantCulture)} entries deleted.");
        return 0;
    }
}
