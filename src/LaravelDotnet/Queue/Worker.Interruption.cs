namespace LaravelDotnet.Queue;

public interface IInterruptible { void Interrupted(int signal); }

public partial class Worker
{
    private QueueJob? currentJob;
    public QueueJob? CurrentJob { get => Volatile.Read(ref currentJob); set => Volatile.Write(ref currentJob, value); }
    public void Interrupt(int signal, WorkerOptions? options = null, string? connectionName = null, string? queues = null)
    {
        ShouldQuit = true; events.DispatchEvent(new Events.WorkerInterrupted(connectionName, queues, options, signal)); NotifyJobOfSignal(signal);
    }
    public void NotifyJobOfSignal(int signal)
    {
        var job = CurrentJob;
        if (job?.BeginInterruption() is not { } interruptible) return;
        try { interruptible.Interrupted(signal); events.DispatchEvent(new Events.JobInterrupted(job.ConnectionName, job, signal)); }
        finally { job.EndInterruption(); }
    }
}
