using System.Globalization;
using System.Text.Json.Serialization;
using LaravelDotnet.Database;
using LaravelDotnet.Queue.Events;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public enum WorkerStopReason
{
    [JsonStringEnumMemberName("interrupted")] Interrupted,
    [JsonStringEnumMemberName("lost_connection")] LostConnection,
    [JsonStringEnumMemberName("max_jobs")] MaxJobsExceeded,
    [JsonStringEnumMemberName("memory")] MaxMemoryExceeded,
    [JsonStringEnumMemberName("max_time")] MaxTimeExceeded,
    [JsonStringEnumMemberName("empty")] QueueEmpty,
    [JsonStringEnumMemberName("empty_for")] QueueEmptyFor,
    [JsonStringEnumMemberName("restart_signal")] ReceivedRestartSignal,
    [JsonStringEnumMemberName("timed_out")] TimedOut
}

public partial class Worker
{
    private volatile bool shouldQuit;
    private volatile bool paused;
    public bool ShouldQuit { get => shouldQuit; set => shouldQuit = value; }
    public bool Paused { get => paused; set => paused = value; }
    public bool Restartable { get; set; } = true;
    public bool FlushStickyConnections { get; set; }
    private DatabaseConnectionRegistry? databaseConnections;
    public Worker SetDatabaseConnections(DatabaseConnectionRegistry connections)
    { databaseConnections = connections ?? throw new ArgumentNullException(nameof(connections)); return this; }
    public bool StopOnLostConnection { get; set; } = true;
    public bool LostConnection { get; private set; }
    public int MemoryExceededExitCode { get; set; } = 12;
    public int JobsProcessed { get; private set; }
    public double? LastJobProcessedAt { get; private set; }
    public WorkerStopReason? LastStopReason { get; private set; }
    public async ValueTask<int> DaemonAsync(string connectionName, string queues, WorkerOptions? options = null, CancellationToken cancellationToken = default)
    {
        using var interruption = BeginDaemonInterruption();
        options ??= new(); var lastRestart = RestartTimestamp(); var start = CurrentTime(); JobsProcessed = 0; LastJobProcessedAt = null; LastStopReason = null;
        using var polling = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, interruption.Token);
        var pollingToken = polling.Token;
        using var cancellation = cancellationToken.Register(() => { try { Interrupt(15, options, connectionName, queues); } catch (Exception error) { reporter.Report(error); } });
        events.DispatchEvent(new WorkerStarting(connectionName, queues, options));
        try
        {
            while (true)
            {
                if (cancellationToken.IsCancellationRequested || ShouldQuit) return Stop(0, options, LostConnection ? WorkerStopReason.LostConnection : WorkerStopReason.Interrupted, connectionName, queues);
                QueueJob? job = null;
                if (!DaemonShouldRun(options, connectionName, queues)) await SleepAsync(options.Sleep > 0 ? options.Sleep : 1, pollingToken).ConfigureAwait(false);
                else
                {
                    resetScope?.Invoke();
                    if (FlushStickyConnections) databaseConnections?.ForgetRecordModificationState();
                    job = await GetNextJobAsync(connectionName, queues, pollingToken).ConfigureAwait(false);
                    using var alarmCancellation = new CancellationTokenSource();
                    var alarm = WatchTimeoutAsync(connectionName, queues, job, options, alarmCancellation.Token);
                    try
                    {
                        if (job is not null)
                        {
                            JobsProcessed++; await RunJobAsync(connectionName, job, options).ConfigureAwait(false); LastJobProcessedAt = CurrentTime();
                            if (options.Rest > 0) await SleepAsync(options.Rest, pollingToken).ConfigureAwait(false);
                        }
                        else { events.DispatchEvent(new WorkerIdle(connectionName, queues, options)); await SleepAsync(options.Sleep, pollingToken).ConfigureAwait(false); }
                    }
                    finally
                    {
                        alarmCancellation.Cancel();
                        try { await alarm.ConfigureAwait(false); } catch (OperationCanceledException) when (alarmCancellation.IsCancellationRequested) { }
                    }
                }
                var stop = StopIfNecessary(options, lastRestart, start, job);
                if (stop is { } result) return Stop(result.Status, options, result.Reason, connectionName, queues);
                await Task.Yield();
            }
        }
        catch (OperationCanceledException) when (pollingToken.IsCancellationRequested) { return Stop(0, options, LostConnection ? WorkerStopReason.LostConnection : WorkerStopReason.Interrupted, connectionName, queues); }
    }
    protected virtual bool DaemonShouldRun(WorkerOptions options, string connectionName, string queues) =>
        (options.Force || !(isDownForMaintenance?.Invoke() ?? false)) && !Paused && events.UntilEvent(new Looping(connectionName, queues, options)) is not false;
    protected virtual (int Status, WorkerStopReason Reason)? StopIfNecessary(WorkerOptions options, object? lastRestart, double startTime, QueueJob? job)
    {
        if (LostConnection) return (0, WorkerStopReason.LostConnection);
        if (ShouldQuit) return (0, WorkerStopReason.Interrupted);
        if (MemoryExceeded(options.Memory)) return (MemoryExceededExitCode, WorkerStopReason.MaxMemoryExceeded);
        if (Restartable && !Arr.ValuesEqual(RestartTimestamp(), lastRestart, strict: false)) return (0, WorkerStopReason.ReceivedRestartSignal);
        if (options.StopWhenEmpty && job is null) return (0, WorkerStopReason.QueueEmpty);
        if (options.StopWhenEmptyFor != 0 && job is null && CurrentTime() - (LastJobProcessedAt ?? startTime) >= options.StopWhenEmptyFor) return (0, WorkerStopReason.QueueEmptyFor);
        if (options.MaxTime != 0 && CurrentTime() - startTime >= options.MaxTime) return (0, WorkerStopReason.MaxTimeExceeded);
        if (options.MaxJobs != 0 && JobsProcessed >= options.MaxJobs) return (0, WorkerStopReason.MaxJobsExceeded);
        return null;
    }
    public int Stop(int status = 0, WorkerOptions? options = null, WorkerStopReason? reason = null, string? connectionName = null, string? queues = null)
    {
        LastStopReason = reason; events.DispatchEvent(new WorkerStopping(status, options, reason, JobsProcessed, LastJobProcessedAt, CurrentMemoryUsage(), connectionName, queues)); return status;
    }
    public virtual bool MemoryExceeded(object memoryLimit)
    {
        var value = DataString.Read(memoryLimit, false) ?? "0";
        var limit = value.EndsWith('%') ? AvailableMemoryLimit() * double.Parse(value[..^1], CultureInfo.InvariantCulture) / 100 : Math.Truncate(Convert.ToDouble(memoryLimit, CultureInfo.InvariantCulture));
        return limit > 0 && CurrentMemoryUsage() >= limit;
    }
    protected virtual double CurrentMemoryUsage() => GC.GetTotalMemory(false) / 1048576d;
    protected virtual double AvailableMemoryLimit() => GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1048576d;
    protected virtual double CurrentTime() => time.GetUtcNow().ToUnixTimeMilliseconds() / 1000d;
    private object? RestartTimestamp() => Restartable ? cache?.Get("illuminate:queue:restart") : null;
    private void DetectLostConnection(Exception error)
    {
        if (StopOnLostConnection && (services.GetService<LostConnectionDetector>() ?? new LostConnectionDetector()).CausedByLostConnection(error)) LostConnection = true;
    }
}
