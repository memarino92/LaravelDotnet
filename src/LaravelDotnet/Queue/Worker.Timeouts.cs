using LaravelDotnet.Queue.Events;
using LaravelDotnet.Support;

namespace LaravelDotnet.Queue;

public sealed class TimeoutExceededException(QueueJob job) : Exception(job.ResolveName() + " has timed out.")
{ public QueueJob Job { get; } = job; }

public partial class Worker
{
    public bool KillOnTimeout { get; set; } = true;
    public int TimedOutExitCode { get; set; } = 1;
    public static int TimeoutForJob(QueueJob? job, WorkerOptions options) => job?.Timeout ?? options.Timeout;
    private Task WatchTimeoutAsync(string connectionName, string queues, QueueJob? job, WorkerOptions options, CancellationToken cancellationToken)
    {
        var timeout = TimeoutForJob(job, options);
        if (timeout <= 0) return Task.CompletedTask;
        // A dedicated watchdog must also run when a synchronous command blocks its caller.
        return Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(timeout), time, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            HandleJobTimeout(connectionName, queues, job, options);
        }, cancellationToken);
    }
    public void HandleJobTimeout(string connectionName, string queues, QueueJob? job, WorkerOptions options)
    {
        job?.HoldRunningCompletion();
        try
        {
        if (job is not null)
        {
            try { NotifyJobOfSignal(14); } catch (Exception error) { reporter.Report(error); }
            var exceeded = new TimeoutExceededException(job);
            var until = job.RetryUntil; var maximum = job.MaxTries ?? options.MaxTries;
            if (until is not null and not 0 ? until.Value <= time.GetUtcNow().ToUnixTimeSeconds() : maximum > 0 && job.Attempts >= maximum) job.Fail(exceeded);
            CountException(job, exceeded);
            if (job.ShouldFailOnTimeout) job.Fail(exceeded);
            events.DispatchEvent(new JobTimedOut(job.ConnectionName, job, TimeoutForJob(job, options)));
            if (!KillOnTimeout) throw exceeded;
            if (cache is not null && Arr.Truthy(job.Payload.GetValueOrDefault("countCrashesAsExceptions"))) cache.Forget("job-processing:" + job.Uuid);
        }
        Kill(TimedOutExitCode, options, WorkerStopReason.TimedOut, connectionName, queues);
        }
        finally { job?.EndInterruption(); }
    }
}
