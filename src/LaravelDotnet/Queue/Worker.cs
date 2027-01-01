using System.Globalization;
using LaravelDotnet.Cache;
using LaravelDotnet.Events;
using LaravelDotnet.Queue.Events;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public sealed class WorkerOptions
{
    public object Backoff { get; set; } = 0;
    public double Sleep { get; set; } = 3;
    public int MaxTries { get; set; } = 1;
    public object Memory { get; set; } = 128;
    public bool StopWhenEmpty { get; set; }
    public double StopWhenEmptyFor { get; set; }
    public int MaxJobs { get; set; }
    public double MaxTime { get; set; }
    public double Rest { get; set; }
    public bool Force { get; set; }
    public int Timeout { get; set; } = 60;
}
public interface IQueueExceptionRetryPolicy { bool ShouldStopRetries(Exception error); }
public sealed class MaxAttemptsExceededException(QueueJob job) : Exception(job.ResolveName() + " has been attempted too many times.")
{ public QueueJob Job { get; } = job; }

/// <summary>Runs individual polling iterations and executes queue jobs with Laravel retry policy.</summary>
public partial class Worker(IServiceProvider services, QueueManager manager, EventDispatcher events, IQueueExceptionReporter reporter, TimeProvider? clock = null,
    Func<bool>? isDownForMaintenance = null, Action? resetScope = null)
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private CacheRepository? cache;
    private readonly HashSet<string> pausedQueues = new(StringComparer.Ordinal);
    public bool ReportJobExceptions { get; set; } = true;
    public bool Pausable { get; set; } = true;
    public void SetCache(CacheRepository repository) => cache = repository;
    public virtual ValueTask SleepAsync(double seconds, CancellationToken cancellationToken = default) => seconds <= 0 ? ValueTask.CompletedTask : new(Task.Delay(TimeSpan.FromSeconds(seconds), time, cancellationToken));
    public async ValueTask<QueueJob?> RunNextJobAsync(string connectionName, string queues, WorkerOptions? options = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested(); options ??= new(); var job = await GetNextJobAsync(connectionName, queues, cancellationToken).ConfigureAwait(false);
        if (job is null) { await SleepAsync(options.Sleep, cancellationToken).ConfigureAwait(false); return null; }
        await RunJobAsync(connectionName, job, options).ConfigureAwait(false); return job;
    }
    protected virtual async ValueTask<QueueJob?> GetNextJobAsync(string connectionName, string queues, CancellationToken cancellationToken)
    {
        var connection = manager.Connection(connectionName);
        if (connection is not IQueueConsumer consumer) throw new InvalidOperationException("This queue connection does not support worker polling.");
        var label = (connection as IQueueConnection)?.ConnectionName ?? connectionName; QueueJob? job = null;
        events.DispatchEvent(new JobPopping(label, queues));
        try
        {
            QueueJob? Pop(string queue, int index = 0) => consumer is IIndexedQueueConsumer indexed ? indexed.Pop(queue, index) : consumer.Pop(queue);
            if (PopCallbacks.Value?.GetValueOrDefault(Name ?? "") is { } callback)
            {
                job = await callback(Pop, queues).ConfigureAwait(false);
                if (job is not null) events.DispatchEvent(new JobPopped(label, job));
                return job;
            }
            var requested = queues.Split(','); var paused = cache is not null && Pausable ? manager.GetPausedQueues(label, requested) : [];
            foreach (var name in paused.Except(pausedQueues)) events.DispatchEvent(new WorkerQueuePaused(label, name));
            foreach (var name in pausedQueues.Except(paused)) events.DispatchEvent(new WorkerQueueResumed(label, name));
            pausedQueues.Clear(); pausedQueues.UnionWith(paused);
            for (var index = 0; index < requested.Length; index++)
                if (!pausedQueues.Contains(requested[index]) && (job = Pop(requested[index], index)) is not null) { events.DispatchEvent(new JobPopped(label, job)); break; }
        }
        catch (Exception error) { job = null; reporter.Report(error); DetectLostConnection(error); await SleepAsync(1, cancellationToken).ConfigureAwait(false); }
        return job;
    }
    protected virtual async ValueTask RunJobAsync(string connectionName, QueueJob job, WorkerOptions options)
    {
        CurrentJob = job;
        try { try { await ProcessAsync(connectionName, job, options).ConfigureAwait(false); } catch (Exception error) { if (ReportJobExceptions) reporter.Report(error); DetectLostConnection(error); } }
        finally { CurrentJob = null; }
    }
    public async ValueTask ProcessAsync(string connectionName, QueueJob job, WorkerOptions? options = null)
    {
        options ??= new(); Exception? failure = null; double? duration = null; job.PrepareForExecution(services);
        try
        {
            events.DispatchEvent(new JobProcessing(connectionName, job));
            var maxTries = job.MaxTries ?? options.MaxTries; var until = job.RetryUntil; var now = time.GetUtcNow().ToUnixTimeSeconds();
            if (until is not null and not 0 ? now > until.Value : maxTries != 0 && job.Attempts > maxTries) { var exceeded = new MaxAttemptsExceededException(job); job.Fail(exceeded); throw exceeded; }
            CheckPreviousCrash(job);
            if (job.IsDeleted) { events.DispatchEvent(new JobProcessed(connectionName, job)); return; }
            var started = time.GetTimestamp();
            try { await job.FireAsync(services).ConfigureAwait(false); }
            finally { duration = Math.Round(time.GetElapsedTime(started).TotalMilliseconds, 2, MidpointRounding.AwayFromZero); }
            events.DispatchEvent(new JobProcessed(connectionName, job, duration));
            if (job.IsReleased && !job.IsDeleted) events.DispatchEvent(new JobReleased(connectionName, job));
        }
        catch (Exception error)
        {
            failure = error;
            try
            {
                if (!job.HasFailed)
                {
                    var until = job.RetryUntil; var maxTries = job.MaxTries ?? options.MaxTries;
                    if (until is not null and not 0 ? until.Value <= time.GetUtcNow().ToUnixTimeSeconds() : maxTries > 0 && job.Attempts >= maxTries) job.Fail(error);
                    CountException(job, error);
                    var policy = reporter as IQueueExceptionRetryPolicy ?? services.GetService<IQueueExceptionRetryPolicy>();
                    if (policy?.ShouldStopRetries(error) == true) job.Fail(error);
                }
                events.DispatchEvent(new JobExceptionOccurred(connectionName, job, error));
            }
            finally
            {
                if (!job.IsDeletedOrReleased && !job.HasFailed) { var backoff = CalculateBackoff(job, options); job.Release(backoff); events.DispatchEvent(new JobReleasedAfterException(connectionName, job, backoff, error)); }
            }
            throw;
        }
        finally
        {
            if (cache is not null && Arr.Truthy(job.Payload.GetValueOrDefault("countCrashesAsExceptions"))) cache.Forget("job-processing:" + job.Uuid);
            events.DispatchEvent(new JobAttempted(connectionName, job, failure, duration, PeakMemoryUsage()));
        }
    }
    private void CheckPreviousCrash(QueueJob job)
    {
        if (cache is null || !Arr.Truthy(job.Payload.GetValueOrDefault("countCrashesAsExceptions")) || job.Uuid is null || job.MaxExceptions is null) return;
        if (cache.Add("job-processing:" + job.Uuid, true, TimeSpan.FromDays(1))) return;
        var error = new MaxAttemptsExceededException(job); CountException(job, error); if (job.HasFailed) throw error;
    }
    private void CountException(QueueJob job, Exception error)
    {
        if (cache is null || job.Uuid is not { } uuid || job.MaxExceptions is not { } maximum) return;
        var key = "job-exceptions:" + uuid; if (!Arr.Truthy(cache.Get(key))) cache.Put(key, 0L, TimeSpan.FromDays(1));
        if (cache.Store.Increment(key) >= maximum) { cache.Forget(key); job.Fail(error); }
    }
    public static int CalculateBackoff(QueueJob job, WorkerOptions options)
    {
        var value = job.Backoff ?? options.Backoff;
        var items = value is System.Collections.IEnumerable list && value is not string ? list.Cast<object?>().Select(item => DataString.Read(item, false) ?? "").ToArray() : (DataString.Read(value, false) ?? "").Split(',');
        if (items.Length == 0) return 0; var index = job.Attempts - 1; var text = index >= 0 && index < items.Length ? items[index] : items[^1];
        return (int)Math.Truncate(double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : 0);
    }
    private static double PeakMemoryUsage() { using var process = System.Diagnostics.Process.GetCurrentProcess(); return process.PeakWorkingSet64 / 1048576d; }
}
