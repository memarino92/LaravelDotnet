using System.Globalization;
using System.Text;
using System.Text.Json;
using LaravelDotnet.Cache;
using LaravelDotnet.Events;
using LaravelDotnet.Queue.Events;
using LaravelDotnet.Support;

namespace LaravelDotnet.Queue;

/// <summary>The queue:work command behavior for an application-owned console entry point.</summary>
public sealed class QueueWorkCommand(Worker worker, QueueManager manager, EventDispatcher events, CacheRepository cache,
    TimeProvider? clock = null, TimeZoneInfo? outputTimeZone = null, Func<bool>? isDownForMaintenance = null)
{
    public const string Signature = "queue:work {connection?} {--name=default} {--queue=} {--daemon} {--once} {--stop-when-empty} {--stop-when-empty-for=0} {--delay=0} {--backoff=0} {--max-jobs=0} {--max-time=0} {--force} {--memory=128} {--sleep=3} {--rest=0} {--timeout=60} {--tries=1} {--json}";
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private int running;
    public string GetQueue(string connection, QueueWorkCommandOptions options) => Arr.Truthy(options.Queue) ? options.Queue! : manager.DefaultQueue(connection);
    public static WorkerOptions GatherWorkerOptions(QueueWorkCommandOptions options) => new()
    {
        Backoff = Arr.CompareValues(options.Backoff, options.Delay) >= 0 ? options.Backoff : options.Delay,
        Memory = options.Memory, Timeout = options.Timeout, Sleep = options.Sleep, MaxTries = options.MaxTries, Force = options.Force,
        StopWhenEmpty = options.StopWhenEmpty, StopWhenEmptyFor = options.StopWhenEmptyFor, MaxJobs = options.MaxJobs,
        MaxTime = options.MaxTime, Rest = options.Rest
    };
    public async ValueTask<int> ExecuteAsync(QueueWorkCommandOptions? options = null, TextWriter? output = null, CancellationToken cancellationToken = default)
    {
        if (Interlocked.CompareExchange(ref running, 1, 0) != 0) throw new InvalidOperationException("This queue work command is already running.");
        var subscriptions = new List<IDisposable>();
        try
        {
            cancellationToken.ThrowIfCancellationRequested(); options ??= new(); output ??= Console.Out;
            if (options.Once && !options.Force && (isDownForMaintenance?.Invoke() ?? false)) { await worker.SleepAsync(options.Sleep, cancellationToken).ConfigureAwait(false); return 0; }
            var connection = Arr.Truthy(options.Connection) ? options.Connection! : manager.GetDefaultDriver(); var queues = GetQueue(connection, options);
            var configured = GatherWorkerOptions(options); worker.SetName(options.Name); worker.SetCache(cache);
            var started = new Dictionary<QueueJob, long>(ReferenceEqualityComparer.Instance); var outputGate = new Lock();
            DateTimeOffset Now() => TimeZoneInfo.ConvertTime(time.GetUtcNow(), outputTimeZone ?? TimeZoneInfo.Utc);
            string Stamp() => Now().ToString("yyyy-MM-dd'T'HH:mm:ss.ffffffzzz", CultureInfo.InvariantCulture);
            string CliStamp() => Now().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            void Write(object value) => output.WriteLine(JsonSerializer.Serialize(value));
            void Job(QueueJob job, string status, Exception? error = null)
            {
                lock (outputGate)
                {
                    if (options.Quiet) return;
                    if (status == "starting") started[job] = time.GetTimestamp();
                    var duration = started.TryGetValue(job, out var timestamp) ? time.GetElapsedTime(timestamp).TotalSeconds : 0;
                    if (status != "starting") started.Remove(job);
                    if (options.Json)
                    {
                        var log = new Dictionary<string, object?>
                        {
                            ["level"] = status is "starting" or "success" ? "info" : "warning", ["id"] = job.Id, ["uuid"] = job.Uuid,
                            ["connection"] = job.ConnectionName, ["queue"] = job.Queue, ["job"] = job.ResolveName(), ["status"] = status,
                            ["result"] = job.IsDeleted ? "deleted" : job.IsReleased ? "released" : job.HasFailed ? "failed" : "",
                            ["attempts"] = job.Attempts, ["exception"] = error?.GetType().FullName, ["message"] = error?.Message, ["timestamp"] = Stamp()
                        }.Where(pair => Arr.Truthy(pair.Value)).ToDictionary();
                        if (status != "starting") log["duration"] = Math.Round(duration, 6, MidpointRounding.AwayFromZero);
                        Write(log);
                    }
                    else
                    {
                        var result = status == "starting" ? "RUNNING" : status == "success" ? job.IsReleased ? "RELEASED" : "DONE" : "FAIL";
                        var detail = options.Verbose ? $" {job.Id} {job.ConnectionName} {job.Queue}" : "";
                        var name = job.ResolveName(); var prefix = $"  {CliStamp()} {name}{detail}".TrimEnd(' ', '\t', '\r', '\n', '\0', '\v');
                        int Length(string? value) => value?.EnumerateRunes().Count() ?? 0;
                        var runTime = FormatDuration(duration * 1000);
                        var memory = options.Verbose && status != "starting" ? Math.Round(GC.GetTotalMemory(false) / 1048576d, 1, MidpointRounding.AwayFromZero).ToString("0.#", CultureInfo.InvariantCulture) + "MB" : "";
                        var extra = options.Verbose ? Length(job.Id) + Length(job.ConnectionName) + Length(job.Queue) + (status == "starting" ? 2 : Length(memory) + 3) : 0;
                        var dots = Math.Max(options.TerminalWidth - Length(name) - extra - (status == "starting" ? 33 : Length(runTime) + Length(result) + 27), 0);
                        var timing = status == "starting" ? "" : runTime + (memory.Length == 0 ? " " : " " + memory + " ");
                        output.WriteLine(prefix + " " + new string('.', dots) + " " + timing + result);
                    }
                }
            }
            void QueueStatus(string? name, string queue, string status)
            {
                lock (outputGate)
                {
                    if (options.Quiet) return;
                    if (options.Json) Write(new { level = "warning", connection = name, queue, status, timestamp = Stamp() });
                    else output.WriteLine($"  {CliStamp()} Queue {queue} {status.ToUpperInvariant()}");
                }
            }
            subscriptions.Add(events.Subscribe<JobProcessing>(value => Job(value.Job, "starting")));
            subscriptions.Add(events.Subscribe<JobProcessed>(value => { if (!value.Job.HasFailed) Job(value.Job, "success"); }));
            subscriptions.Add(events.Subscribe<JobReleasedAfterException>(value => Job(value.Job, "released_after_exception")));
            subscriptions.Add(events.Subscribe<JobFailed>(value => Job(value.Job, "failed", value.Exception)));
            subscriptions.Add(events.Subscribe<WorkerQueuePaused>(value => QueueStatus(value.ConnectionName, value.Queue, "paused")));
            subscriptions.Add(events.Subscribe<WorkerQueueResumed>(value => QueueStatus(value.ConnectionName, value.Queue, "resumed")));
            subscriptions.Add(events.Subscribe<WorkerStopping>(value =>
            {
                lock (outputGate)
                {
                    if (options.Quiet || value.Reason is not { } reason) return;
                    if (options.Json) Write(new Dictionary<string, object?> {
                        ["level"] = value.Status == 0 ? "info" : "warning", ["connection"] = value.ConnectionName, ["queue"] = value.Queue,
                        ["status"] = "stopped", ["reason"] = ReasonKey(reason), ["exit_code"] = value.Status, ["jobs_processed"] = value.JobsProcessed,
                        ["memory"] = value.MemoryUsage is { } memory ? Math.Round(memory, 1, MidpointRounding.AwayFromZero) : null, ["timestamp"] = Stamp() });
                    else output.WriteLine($"  {CliStamp()} Worker STOPPED {ReasonDescription(reason)}");
                }
            }));
            if (!options.Once && options.ListenForSignals) subscriptions.Add(worker.ListenForSignals(connection, queues, configured));
            if (options.Once) { await worker.RunNextJobAsync(connection, queues, configured, cancellationToken).ConfigureAwait(false); return 0; }
            return await worker.DaemonAsync(connection, queues, configured, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            List<Exception>? cleanup = null;
            foreach (var subscription in subscriptions.AsEnumerable().Reverse())
                try { subscription.Dispose(); } catch (Exception error) { (cleanup ??= []).Add(error); }
            Volatile.Write(ref running, 0);
            if (cleanup is not null) throw new AggregateException("Queue work command subscription cleanup failed.", cleanup);
        }
    }
    internal static string FormatDuration(double milliseconds)
    {
        if (milliseconds <= 1000) return Math.Round(milliseconds, 2, MidpointRounding.AwayFromZero).ToString("N2", CultureInfo.InvariantCulture) + "ms";
        var remaining = checked((long)Math.Floor(milliseconds / 1000)); var parts = new List<string>();
        foreach (var (seconds, unit) in new (long, string)[] { (29030400, "yr"), (2419200, "mo"), (604800, "w"), (86400, "d"), (3600, "h"), (60, "m"), (1, "s") })
        {
            var count = remaining / seconds; remaining %= seconds; if (count > 0) parts.Add(count.ToString(CultureInfo.InvariantCulture) + unit);
        }
        return string.Join(' ', parts);
    }
    private static string ReasonKey(WorkerStopReason reason) => reason switch {
        WorkerStopReason.Interrupted => "interrupted", WorkerStopReason.LostConnection => "lost_connection", WorkerStopReason.MaxJobsExceeded => "max_jobs",
        WorkerStopReason.MaxMemoryExceeded => "memory", WorkerStopReason.MaxTimeExceeded => "max_time", WorkerStopReason.QueueEmpty => "empty",
        WorkerStopReason.QueueEmptyFor => "empty_for", WorkerStopReason.ReceivedRestartSignal => "restart_signal", WorkerStopReason.TimedOut => "timed_out", _ => throw new ArgumentOutOfRangeException(nameof(reason)) };
    private static string ReasonDescription(WorkerStopReason reason) => reason switch {
        WorkerStopReason.Interrupted => "Interrupted", WorkerStopReason.LostConnection => "Lost connection", WorkerStopReason.MaxJobsExceeded => "Maximum jobs exceeded",
        WorkerStopReason.MaxMemoryExceeded => "Memory limit exceeded", WorkerStopReason.MaxTimeExceeded => "Maximum run time exceeded", WorkerStopReason.QueueEmpty => "Queue empty",
        WorkerStopReason.QueueEmptyFor => "Queue empty for the configured duration", WorkerStopReason.ReceivedRestartSignal => "Received restart signal", WorkerStopReason.TimedOut => "Job timed out", _ => throw new ArgumentOutOfRangeException(nameof(reason)) };
}
