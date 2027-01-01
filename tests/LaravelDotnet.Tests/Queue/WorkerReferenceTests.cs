using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Cache;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class WorkerReferenceTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-worker.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) if (!row.TryGetProperty("phase", out _)) yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task OriginalWorkerAssertionsReplay(string source, string expected)
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var events = new EventDispatcher(); var recorded = new List<object>();
        events.Listen<JobPopping>(value => recorded.Add(value)); events.Listen<JobPopped>(value => recorded.Add(value)); events.Listen<JobProcessing>(value => recorded.Add(value)); events.Listen<JobProcessed>(value => recorded.Add(value)); events.Listen<JobAttempted>(value => recorded.Add(value)); events.Listen<JobExceptionOccurred>(value => recorded.Add(value)); events.Listen<JobReleased>(value => recorded.Add(value)); events.Listen<JobReleasedAfterException>(value => recorded.Add(value));
        var reporter = new Reporter(); var connection = new Connection(); var manager = new QueueManager(services, new QueueManagerOptions { DefaultConnection = "default" }.AddConnection("default", _ => connection));
        var clock = new Clock(); var worker = new TestWorker(services, manager, events, reporter, clock); var options = new WorkerOptions(); var assertions = new List<object?[]>();
        void True(bool value) { Assert.True(value); assertions.Add(["true", value]); } void False(bool value) { Assert.False(value); assertions.Add(["false", value]); }
        void Same(object? value) => assertions.Add(["same", value]); void Equal(object? value) => assertions.Add(["equal", value is Exception error ? new { exception = error.GetType().Name } : value]);
        void Null(object? value) { Assert.Null(value); assertions.Add(["null", true]); }
        void Once<T>() { Assert.Single(recorded.OfType<T>()); Same(recorded.OfType<T>().Count()); }
        void Dispatched<T>(Func<T, bool> predicate) { Assert.Contains(recorded.OfType<T>(), value => predicate(value)); assertions.Add(["true", true]); }
        void None<T>() { Assert.Empty(recorded.OfType<T>()); assertions.Add(["count", 0]); }
        void Reported(Exception error) { Assert.Contains(reporter.Errors, value => ReferenceEquals(value, error)); assertions.Add(["true", true]); }
        void MaxReported() { Assert.Contains(reporter.Errors, value => value is MaxAttemptsExceededException); assertions.Add(["contains", true]); }
        void MaxInstance(Exception? value) { Assert.IsType<MaxAttemptsExceededException>(value); assertions.Add(["instance", nameof(MaxAttemptsExceededException)]); }
        async Task Run(Job job, string queues = "queue") { connection.Add("queue", job); await worker.RunNextJobAsync("default", queues, options); }
        var failure = new RuntimeException();
        switch (source)
        {
            case "testJobCanBeFired":
                var fired = new Job(); await Run(fired); True(fired.Fired); Once<JobPopping>(); Once<JobPopped>(); Once<JobProcessing>(); Once<JobProcessed>(); Dispatched<JobProcessed>(value => value.Duration is double); break;
            case "testJobPoppingEvent": var popping = new Job(); await Run(popping); True(popping.Fired); Once<JobPopping>(); Dispatched<JobPopping>(value => value.ConnectionName == "default" && value.Queue == "queue"); break;
            case "testJobCanBeFiredBasedOnPriority":
                var high = new Job(); var next = new Job(); var low = new Job(); connection.Add("high", high, next); connection.Add("low", low);
                await worker.RunNextJobAsync("default", "high,low", options); True(high.Fired); False(next.Fired); False(low.Fired); await worker.RunNextJobAsync("default", "high,low", options); True(next.Fired); False(low.Fired); await worker.RunNextJobAsync("default", "high,low", options); True(low.Fired); break;
            case "testExceptionIsReportedIfConnectionThrowsExceptionOnJobPop": connection.PopError = failure; await worker.RunNextJobAsync("default", "queue", options); Reported(failure); break;
            case "testWorkerSleepsWhenQueueIsEmpty": options.Sleep = 5; await worker.RunNextJobAsync("default", "queue", options); Equal(worker.SleptFor); break;
            case "testJobIsReleasedOnException":
                var released = new Job(_ => throw failure); options.Backoff = 10; await Run(released); Equal(released.ReleaseAfter); False(released.IsDeleted); Reported(failure); Once<JobExceptionOccurred>(); None<JobProcessed>(); break;
            case "testJobAttemptedEventIsDispatched":
                var attempted = new Job(_ => throw failure); await Run(attempted); Once<JobAttempted>(); Dispatched<JobAttempted>(value => value.ConnectionName == "default" && ReferenceEquals(value.Job, attempted) && ReferenceEquals(value.Exception, failure) && !value.Successful() && value.Duration is double && value.MemoryUsage > 0); break;
            case "testJobIsFailedIfExceptionHandlerSaysItShouldntRetry":
                var stopped = new Job(_ => throw failure); reporter.StopRetries = true; options.Backoff = 10; await Run(stopped); Null(stopped.ReleaseAfter); True(stopped.IsDeleted); Assert.Same(failure, stopped.FailedWith); Equal(stopped.FailedWith); None<JobReleasedAfterException>(); break;
            case "testExceptionIsNotReportedIfReportJobExceptionsIsDisabled": worker.ReportJobExceptions = false; options.Backoff = 10; await Run(new Job(_ => throw failure)); Assert.Empty(reporter.Errors); assertions.Add(["empty", true]); Once<JobExceptionOccurred>(); break;
            case "testJobIsNotReleasedIfItHasExceededMaxAttempts": case "testJobIsNotReleasedIfItHasExpired":
                var exhausted = new Job(value => { value.AttemptCount++; throw failure; }) { AttemptCount = source.EndsWith("Expired", StringComparison.Ordinal) ? 0 : 1 };
                options.MaxTries = 2; if (source.EndsWith("Expired", StringComparison.Ordinal)) { exhausted.Deadline = clock.Now.AddSeconds(1).ToUnixTimeSeconds(); clock.Now = clock.Now.AddSeconds(1); options.MaxTries = 1; }
                await Run(exhausted); Null(exhausted.ReleaseAfter); True(exhausted.IsDeleted); Assert.Same(failure, exhausted.FailedWith); Equal(exhausted.FailedWith); Reported(failure); Once<JobExceptionOccurred>(); None<JobProcessed>(); break;
            case "testJobIsFailedIfItHasAlreadyExceededMaxAttempts": case "testJobIsFailedIfItHasAlreadyExpired":
                var already = new Job(value => value.AttemptCount++) { AttemptCount = 2 }; if (source.EndsWith("Expired", StringComparison.Ordinal)) { already.Deadline = clock.Now.AddSeconds(2).ToUnixTimeSeconds(); already.AttemptCount = 1; clock.Now = clock.Now.AddSeconds(3); }
                await Run(already); Null(already.ReleaseAfter); True(already.IsDeleted); MaxInstance(already.FailedWith); MaxReported(); Once<JobExceptionOccurred>(); None<JobProcessed>(); break;
            case "testJobBasedMaxRetries": var tries = new Job(value => value.AttemptCount++) { AttemptCount = 2, TryLimit = 10 }; await Run(tries); False(tries.IsDeleted); Null(tries.FailedWith); break;
            case "testJobBasedFailedDelay": var delayed = new Job(_ => throw new Exception("Something went wrong.")) { AttemptCount = 1, BackoffValue = 10 }; options.Backoff = 3; options.MaxTries = 0; await Run(delayed); Equal(delayed.ReleaseAfter); break;
            case "testJobDoesNotFireIfDeleted": var deleted = new Job(); deleted.Delete(); await Run(deleted); Once<JobProcessed>(); False(deleted.HasFailed); False(deleted.IsReleased); True(deleted.IsDeleted); Assert.False(deleted.Fired); break;
            case "testJobReleasedEventIsRaisedWhenJobReleasesItself": var selfReleased = new Job(value => value.Release(10)); await Run(selfReleased); True(selfReleased.IsReleased); False(selfReleased.IsDeleted); Once<JobReleased>(); break;
            case "testJobReleasedEvent": var releaseEvent = new Job(_ => throw failure); options.Backoff = 10; await Run(releaseEvent); Once<JobReleasedAfterException>(); Dispatched<JobReleasedAfterException>(value => value.ConnectionName == "default" && ReferenceEquals(value.Job, releaseEvent) && value.Backoff == 10 && ReferenceEquals(value.Exception, failure)); break;
            case "testCrashesAreNotCountedUnlessTheJobCountsCrashesAsExceptions":
                var cache = new CacheRepository(new ArrayCacheStore(clock)); worker.SetCache(cache); var ordinary = new Job { Identifier = "uuid", ExceptionLimit = 1 }; cache.Put("job-processing:uuid", true); await worker.ProcessAsync("default", ordinary); True(ordinary.Fired); False(ordinary.HasFailed); Null(cache.Get("job-exceptions:uuid")); break;
            case "testJobIsFailedIfTheWorkerDiedWhileProcessingItAndItHasExceededMaxExceptions":
                var crashCache = new CacheRepository(new ArrayCacheStore(clock)); worker.SetCache(crashCache); var first = new Job { Identifier = "uuid", ExceptionLimit = 2, CountCrashes = true }; var second = new Job { Identifier = "uuid", ExceptionLimit = 2, CountCrashes = true };
                crashCache.Put("job-processing:uuid", true); await worker.ProcessAsync("default", first); True(first.Fired); False(first.HasFailed); Same(crashCache.Get("job-exceptions:uuid")); crashCache.Put("job-processing:uuid", true); await Assert.ThrowsAsync<MaxAttemptsExceededException>(async () => await worker.ProcessAsync("default", second)); False(second.Fired); MaxInstance(second.FailedWith); Null(crashCache.Get("job-processing:uuid")); break;
            case "testAttemptsThatFinishDoNotLeaveTheirMarkerBehind":
                var finishedCache = new CacheRepository(new ArrayCacheStore(clock)); worker.SetCache(finishedCache); var voluntary = new Job(value => value.Release()) { Identifier = "uuid", ExceptionLimit = 2, CountCrashes = true }; var thrown = new Job(_ => throw failure) { Identifier = "uuid", ExceptionLimit = 2, CountCrashes = true };
                await worker.ProcessAsync("default", voluntary); Null(finishedCache.Get("job-exceptions:uuid")); Null(finishedCache.Get("job-processing:uuid")); await Assert.ThrowsAsync<RuntimeException>(async () => await worker.ProcessAsync("default", thrown)); False(thrown.HasFailed); Same(finishedCache.Get("job-exceptions:uuid")); Null(finishedCache.Get("job-processing:uuid")); break;
            default: throw new InvalidOperationException(source);
        }
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(assertions)), source);
    }
    private sealed class RuntimeException : Exception { }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026,1,1,0,0,0,TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Reporter : IQueueExceptionReporter, IQueueExceptionRetryPolicy { public List<Exception> Errors { get; } = []; public bool StopRetries; public void Report(Exception error) => Errors.Add(error); public bool ShouldStopRetries(Exception error) => StopRetries; }
    private sealed class TestWorker(IServiceProvider services, QueueManager manager, EventDispatcher events, IQueueExceptionReporter reporter, TimeProvider clock) : Worker(services, manager, events, reporter, clock)
    { public double? SleptFor; public override ValueTask SleepAsync(double seconds, CancellationToken cancellationToken = default) { SleptFor = seconds; return ValueTask.CompletedTask; } }
    private sealed class Connection : IQueue, IQueueConnection, IQueueConsumer
    {
        private readonly Dictionary<string, System.Collections.Generic.Queue<QueueJob>> jobs = new(StringComparer.Ordinal); public Exception? PopError; public string? ConnectionName { get; set; }
        public void Add(string queue, params QueueJob[] values) { if (!jobs.TryGetValue(queue, out var stored)) jobs[queue] = stored = new(); foreach (var job in values) stored.Enqueue(job); }
        public QueueJob? Pop(string? queue = null) { if (PopError is { } error) throw error; return jobs.TryGetValue(queue ?? "default", out var stored) && stored.TryDequeue(out var job) ? job : null; }
        public object? Push(object command, string? queue = null) => throw new NotSupportedException(); public object? Later(object delay, object command, string? queue = null) => throw new NotSupportedException(); public void Bulk(IReadOnlyList<object> commands, string? queue = null) => throw new NotSupportedException();
    }
    private sealed class Job(Action<Job>? callback = null) : QueueJob
    {
        public bool Fired; public int AttemptCount; public int? TryLimit; public int? ExceptionLimit; public long? Deadline; public string? Identifier; public object? BackoffValue; public object? ReleaseAfter; public Exception? FailedWith; public bool CountCrashes;
        public override int Attempts => AttemptCount; public override int? MaxTries => TryLimit; public override int? MaxExceptions => ExceptionLimit; public override long? RetryUntil => Deadline; public override string? Uuid => Identifier; public override object? Backoff => BackoffValue;
        public override Dictionary<string, object?> Payload => new() { ["countCrashesAsExceptions"] = CountCrashes };
        public override ValueTask FireAsync(IServiceProvider services) { Fired = true; callback?.Invoke(this); return ValueTask.CompletedTask; }
        public override void Release(object? delay) { base.Release(delay); ReleaseAfter = delay; } public override void Fail(Exception? error = null) { MarkAsFailed(); Delete(); FailedWith = error; }
    }
}
