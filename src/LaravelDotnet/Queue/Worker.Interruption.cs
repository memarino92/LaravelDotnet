namespace LaravelDotnet.Queue;

public interface IInterruptible { void Interrupted(int signal); }

public partial class Worker
{
    private QueueJob? currentJob;
    public QueueJob? CurrentJob { get => Volatile.Read(ref currentJob); set => Volatile.Write(ref currentJob, value); }
    public void Interrupt(int signal, WorkerOptions? options = null, string? connectionName = null, string? queues = null)
    {
        ShouldQuit = true;
        try { events.DispatchEvent(new Events.WorkerInterrupted(connectionName, queues, options, signal)); NotifyJobOfSignal(signal); }
        finally { WakeDaemon(); }
    }
    private readonly Lock daemonWakeGate = new();
    private CancellationTokenSource? daemonWake;
    private void WakeDaemon() { lock (daemonWakeGate) daemonWake?.Cancel(); }
    private DaemonInterruption BeginDaemonInterruption()
    {
        lock (daemonWakeGate)
        {
            if (daemonWake is not null) throw new InvalidOperationException("This worker already has a running daemon.");
            daemonWake = new CancellationTokenSource();
            return new(this, daemonWake);
        }
    }
    private sealed class DaemonInterruption(Worker worker, CancellationTokenSource source) : IDisposable
    {
        public CancellationToken Token => source.Token;
        public void Dispose() { lock (worker.daemonWakeGate) { worker.daemonWake = null; source.Dispose(); } }
    }
    public void NotifyJobOfSignal(int signal)
    {
        var job = CurrentJob;
        if (job?.BeginInterruption() is not { } interruptible) return;
        try { interruptible.Interrupted(signal); events.DispatchEvent(new Events.JobInterrupted(job.ConnectionName, job, signal)); }
        finally { job.EndInterruption(); }
    }
}
