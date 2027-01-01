using LaravelDotnet.Cache;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using LaravelDotnet.Queue.Failed;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class WorkerDatabaseTests
{
    [Fact]
    public async Task DatabaseFailuresReleaseWithScheduledBackoffAndEventuallyComplete()
    {
        using var db = Open(); var clock = new Clock(); var recorder = new Recorder { FailThrough = 2 }; var reporter = new Reporter();
        using var root = Services(db, clock, recorder, reporter).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        var queue = Queue(provider); var worker = provider.GetRequiredService<Worker>(); var options = new WorkerOptions { MaxTries = 3, Backoff = "2,4,8", Sleep = 0 }; var attempts = new List<JobAttempted>(); var processed = new List<JobProcessed>();
        provider.GetRequiredService<EventDispatcher>().Listen<JobAttempted>(value => attempts.Add(value)); provider.GetRequiredService<EventDispatcher>().Listen<JobProcessed>(value => processed.Add(value));
        queue.PushCommand(new Command { Value = "work" });
        var first = Assert.IsType<DatabaseJob>(await worker.RunNextJobAsync("database", "default", options)); Assert.True(first.IsReleased); Assert.False(first.HasFailed); Assert.Equal(1, queue.DelayedSize()); clock.Now = clock.Now.AddSeconds(2);
        var second = Assert.IsType<DatabaseJob>(await worker.RunNextJobAsync("database", "default", options)); Assert.Equal(first.Uuid, second.Uuid); Assert.Equal(2, second.Attempts); Assert.True(second.IsReleased); clock.Now = clock.Now.AddSeconds(4);
        var third = Assert.IsType<DatabaseJob>(await worker.RunNextJobAsync("database", "default", options)); Assert.Equal(3, third.Attempts); Assert.True(third.IsDeleted); Assert.False(third.HasFailed); Assert.Equal(0, queue.TotalSize());
        Assert.Equal(3, attempts.Count); Assert.False(attempts[0].Successful()); Assert.False(attempts[1].Successful()); Assert.True(attempts[2].Successful()); Assert.Single(processed); Assert.Equal(2, reporter.Errors.Count); Assert.All(reporter.Errors, error => Assert.Same(recorder.Error, error));
    }
    [Fact]
    public async Task PermanentFailureRunsAsyncCommandCallbackAndPersistsExactlyOneFailure()
    {
        using var db = Open(); var clock = new Clock(); var recorder = new Recorder { FailThrough = 10 }; var reporter = new Reporter(); var failures = new DatabaseUuidFailedJobProvider(db); failures.CreateRepository();
        using var root = Services(db, clock, recorder, reporter).AddLaravelFailedJobs(_ => failures).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        var queue = Queue(provider); queue.PushCommand(new Command()); var job = Assert.IsType<DatabaseJob>(await provider.GetRequiredService<Worker>().RunNextJobAsync("database", "default", new WorkerOptions { MaxTries = 1, Sleep = 0 }));
        Assert.True(job.HasFailed); Assert.True(job.IsDeleted); Assert.False(job.IsReleased); Assert.Equal(0, queue.TotalSize());
        var command = Assert.IsType<Command>(job.ResolvedJob); Assert.True(command.FailureCallbackRan); Assert.Same(recorder.Error, command.CallbackError); Assert.Same(job, command.Job);
        var stored = Assert.Single(failures.All()); Assert.Equal(job.Uuid, stored.Id); Assert.Equal("database", stored.Connection); Assert.Equal("default", stored.Queue); Assert.Equal(job.RawBody, stored.Payload); Assert.Same(recorder.Error, Assert.Single(reporter.Errors));
    }
    [Fact]
    public async Task PollingSkipsPausedQueuesInPriorityOrderAndEmitsOnlyTransitions()
    {
        using var db = Open(); var recorder = new Recorder(); using var root = Services(db, new Clock(), recorder, new Reporter()).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        var queue = Queue(provider); var manager = provider.GetRequiredService<QueueManager>(); var worker = provider.GetRequiredService<Worker>(); var options = new WorkerOptions { Sleep = 0 }; var paused = 0; var resumed = 0;
        provider.GetRequiredService<EventDispatcher>().Listen<WorkerQueuePaused>(_ => paused++); provider.GetRequiredService<EventDispatcher>().Listen<WorkerQueueResumed>(_ => resumed++);
        queue.PushCommand(new Command { Value = "high" }, "high"); queue.PushCommand(new Command { Value = "low" }, "low"); manager.Pause("database", "high");
        await worker.RunNextJobAsync("database", "high,low", options); Assert.Equal(new[] { "low" }, recorder.Values); Assert.Null(await worker.RunNextJobAsync("database", "high,low", options)); Assert.Equal(1, paused);
        manager.Resume("database", "high"); await worker.RunNextJobAsync("database", "high,low", options); Assert.Equal(new[] { "low", "high" }, recorder.Values); Assert.Equal(1, resumed);
        manager.PauseAll(); queue.PushCommand(new Command(), "high"); Assert.Null(await worker.RunNextJobAsync("database", "high,low", options)); Assert.Equal(1, queue.TotalSize());
        manager.ResumeAll(); await worker.RunNextJobAsync("database", "high,low", options); Assert.Equal(3, paused); Assert.Equal(3, resumed); Assert.Equal(0, queue.TotalSize());
    }
    [Fact]
    public async Task CancellationBeforePollingLeavesTheJobUnreservedAndBackoffReusesLastEntry()
    {
        using var db = Open(); using var root = Services(db, new Clock(), new Recorder(), new Reporter()).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        var queue = Queue(provider); queue.PushCommand(new Command()); using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await provider.GetRequiredService<Worker>().RunNextJobAsync("database", "default", cancellationToken: cancellation.Token)); Assert.Equal(1, queue.PendingSize()); Assert.Equal(0, queue.ReservedSize());
        var fake = new FakeJob { AttemptCount = 4, BackoffSchedule = "1,5,9" }; Assert.Equal(9, Worker.CalculateBackoff(fake, new WorkerOptions { Backoff = 100 })); fake.AttemptCount = 0; Assert.Equal(9, Worker.CalculateBackoff(fake, new WorkerOptions()));
    }
    private static SqliteConnection Open() { var db = new SqliteConnection("Data Source=:memory:"); db.Open(); return db; }
    [Fact]
    public async Task RegisteredNamedHandlersUseScopedDependenciesAndAsyncFailureCallbacks()
    {
        using var db = Open(); var recorder = new Recorder(); var reporter = new Reporter();
        using var root = Services(db, new Clock(), recorder, reporter).AddSingleton(new QueueHandlerRegistry().Register<NamedHandler>("mail")).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        var queue = Queue(provider); var worker = provider.GetRequiredService<Worker>(); queue.Push("mail@Send", new { value = "sent" });
        var sent = Assert.IsType<DatabaseJob>(await worker.RunNextJobAsync("database", "default")); Assert.True(sent.IsDeleted); Assert.Equal(new[] { "sent" }, recorder.Values);
        queue.Push("mail", new { fail = true }); var failed = Assert.IsType<DatabaseJob>(await worker.RunNextJobAsync("database", "default")); Assert.True(failed.HasFailed); Assert.Equal(failed.Uuid, recorder.FailedUuid); Assert.Same(recorder.Error, recorder.CallbackError); Assert.Same(recorder.Error, Assert.Single(reporter.Errors)); Assert.Equal(0, queue.TotalSize());
    }
    [Fact]
    public async Task DateTimeRetryDeadlineIsStoredAsUnixSecondsAndPreventsExpiredExecution()
    {
        using var db = Open(); var clock = new Clock(); var recorder = new Recorder(); var reporter = new Reporter();
        using var root = new ServiceCollection().AddSingleton<TimeProvider>(clock).AddSingleton<IQueueExceptionReporter>(reporter).AddScoped(_ => recorder)
            .AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec().RegisterJson<DeadlineCommand>("deadline")).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var provider = scope.ServiceProvider; var queue = Queue(provider); var until = clock.Now.AddSeconds(1); queue.PushCommand(new DeadlineCommand { RetryUntil = until });
        Assert.Equal(until.ToUnixTimeSeconds(), queue.PendingJobs().Single().Payload.GetProperty("retryUntil").GetInt64()); clock.Now = clock.Now.AddSeconds(2);
        var job = Assert.IsType<DatabaseJob>(await provider.GetRequiredService<Worker>().RunNextJobAsync("database", "default")); Assert.True(job.HasFailed); Assert.Equal(0, recorder.Calls); Assert.IsType<MaxAttemptsExceededException>(Assert.Single(reporter.Errors));
    }
    private static IServiceCollection Services(SqliteConnection db, Clock clock, Recorder recorder, Reporter reporter) => new ServiceCollection().AddSingleton<TimeProvider>(clock).AddSingleton<IQueueExceptionReporter>(reporter).AddScoped(_ => recorder).AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec().RegisterJson<Command>("command"));
    private static DatabaseQueue Queue(IServiceProvider services) { var queue = (DatabaseQueue)services.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository(); return queue; }
    public sealed class Recorder { public int Calls; public int FailThrough; public string? FailedUuid; public Exception? CallbackError; public Exception Error { get; } = new InvalidOperationException("original"); public List<string> Values { get; } = []; }
    public sealed class Command : IShouldQueue, IInteractsWithQueue
    {
        public string Value { get; set; } = ""; public QueueJob? Job { get; set; } public bool FailureCallbackRan { get; private set; } public Exception? CallbackError { get; private set; }
        public void Handle(Recorder recorder) { recorder.Calls++; if (recorder.Calls <= recorder.FailThrough) throw recorder.Error; recorder.Values.Add(Value); }
        public async Task Failed(Exception? error) { await Task.Yield(); FailureCallbackRan = true; CallbackError = error; }
    }
    private sealed class Reporter : IQueueExceptionReporter { public List<Exception> Errors { get; } = []; public void Report(Exception error) => Errors.Add(error); }
    public sealed class NamedHandler(Recorder recorder)
    {
        public ValueTask Fire(QueueJob job, object? data) => Send(job, data);
        public async ValueTask Send(QueueJob job, object? data) { await Task.Yield(); var values = (IReadOnlyDictionary<string, object?>)data!; if (values.GetValueOrDefault("fail") is true) throw recorder.Error; recorder.Values.Add((string)values["value"]!); job.Delete(); }
        public async Task Failed(object? data, Exception? error, string? uuid, QueueJob job) { await Task.Yield(); recorder.FailedUuid = uuid; recorder.CallbackError = error; }
    }
    public sealed class DeadlineCommand : IShouldQueue { public DateTimeOffset RetryUntil { get; set; } public void Handle(Recorder recorder) => recorder.Calls++; }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026,1,1,0,0,0,TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
}
