using LaravelDotnet.Support;

namespace LaravelDotnet.Queue;

/// <summary>Command-level pause/resume guards and messages over shared queue-manager signals.</summary>
public sealed class QueueProcessingControls(QueueManager manager, Worker worker)
{
    public int Pause(string? queue = null, bool all = false, TextWriter? output = null, CancellationToken cancellationToken = default)
        => Change(true, queue, all, output, cancellationToken);

    public int Resume(string? queue = null, bool all = false, TextWriter? output = null, CancellationToken cancellationToken = default)
        => Change(false, queue, all, output, cancellationToken);

    private int Change(bool pause, string? queue, bool all, TextWriter? output, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested(); output ??= TextWriter.Null;
        if (pause && !worker.Pausable) { output.WriteLine("Queue pausing is currently disabled."); return 1; }
        var action = pause ? "paused" : "resumed";
        if (all)
        {
            if (pause) manager.PauseAll(); else manager.ResumeAll();
            output.WriteLine($"Job processing on all queues across all connections has been {action}."); return 0;
        }
        if (!Arr.Truthy(queue)) { output.WriteLine("A queue name is required unless the --all option is used."); return 1; }
        var (connection, selected) = manager.ParseQueue(queue!);
        if (pause) manager.Pause(connection, selected); else manager.Resume(connection, selected);
        output.WriteLine($"Job processing on queue [{connection}:{selected}] has been {action}."); return 0;
    }
}
