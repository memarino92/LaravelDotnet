using LaravelDotnet.Cache;
using LaravelDotnet.Database;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class WorkerDaemonTests
{
    [Fact]
    public async Task DatabaseDaemonDrainsJobsAndReportsFinalLifecycleState()
    {
        using var db = Open(); using var root = Services(db, new Clock()).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider;
        var queue = Queue(provider); queue.BulkCommands([new Command { Value = "first" }, new Command { Value = "second" }]); var worker = provider.GetRequiredService<Worker>(); WorkerStopping? stopped = null;
        provider.GetRequiredService<EventDispatcher>().Listen<WorkerStopping>(value => stopped = value); var options = new WorkerOptions { StopWhenEmpty = true, Sleep = 0, Memory = 0 };
        Assert.Equal(0, await worker.DaemonAsync("database", "default", options)); Assert.Equal(WorkerStopReason.QueueEmpty, worker.LastStopReason); Assert.Equal(new[] { "first", "second" }, provider.GetRequiredService<Recorder>().Values); Assert.Equal(0, queue.TotalSize());
        Assert.Equal(2, stopped!.JobsProcessed); Assert.Same(options, stopped.WorkerOptions); Assert.NotNull(stopped.LastJobProcessedAt); Assert.Equal("database", stopped.ConnectionName);
    }
    [Fact]
    public async Task JobLimitAndRestStopBeforeClaimingAnotherRowAndResetStateBeforeWork()
    {
        using var db = Open(); var clock = new Clock(); using var root = Services(db, clock).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider; var queue = Queue(provider); queue.BulkCommands([new Command(), new Command()]); var resets = 0;
        var worker = new AdvancingWorker(provider, clock, () => resets++); var options = new WorkerOptions { MaxJobs = 1, Rest = 2, Sleep = 0, Memory = 0 };
        Assert.Equal(0, await worker.DaemonAsync("database", "default", options)); Assert.Equal(WorkerStopReason.MaxJobsExceeded, worker.LastStopReason); Assert.Equal(1, queue.PendingSize()); Assert.Equal(1, resets); Assert.Equal(2, clock.Now.ToUnixTimeSeconds()); Assert.Equal(0d, worker.LastJobProcessedAt);
    }
    [Fact]
    public async Task RuntimeLimitBoundsEmptyPollingAndLoopingVetoEvenWithForce()
    {
        using var db = Open(); var clock = new Clock(); using var root = Services(db, clock).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider; var queue = Queue(provider); var worker = new AdvancingWorker(provider, clock);
        Assert.Equal(0, await worker.DaemonAsync("database", "default", new WorkerOptions { MaxTime = 3, Sleep = 2, Memory = 0 })); Assert.Equal(4, clock.Now.ToUnixTimeSeconds()); Assert.Equal(WorkerStopReason.MaxTimeExceeded, worker.LastStopReason);
        queue.PushCommand(new Command()); provider.GetRequiredService<EventDispatcher>().Listen<Looping>(_ => false); var vetoed = new AdvancingWorker(provider, clock);
        Assert.Equal(0, await vetoed.DaemonAsync("database", "default", new WorkerOptions { MaxTime = 1, Sleep = 0, Force = true, Memory = 0 })); Assert.Equal(1, queue.PendingSize()); Assert.Equal(0, vetoed.JobsProcessed);
    }
    [Theory]
    [InlineData(true, WorkerStopReason.ReceivedRestartSignal)]
    [InlineData(false, WorkerStopReason.MaxJobsExceeded)]
    public async Task RestartSignalTakesPriorityWhenPollingIsEnabled(bool restartable, WorkerStopReason reason)
    {
        using var db = Open(); using var root = Services(db, new Clock()).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider; var queue = Queue(provider);
        provider.GetRequiredService<Recorder>().OnHandled = () => provider.GetRequiredService<CacheRepository>().Put("illuminate:queue:restart", 1L); queue.BulkCommands([new Command(), new Command()]); var worker = provider.GetRequiredService<Worker>(); worker.Restartable = restartable;
        Assert.Equal(0, await worker.DaemonAsync("database", "default", new WorkerOptions { MaxJobs = 1, Sleep = 0, Memory = 0 })); Assert.Equal(reason, worker.LastStopReason); Assert.Equal(1, queue.PendingSize());
    }
    [Fact]
    public async Task CancellationDuringIdleSleepCompletesDaemonAndEmitsOneStopEvent()
    {
        using var db = Open(); using var root = Services(db, new Clock()).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var provider = scope.ServiceProvider; Queue(provider);
        var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var stopped = 0; provider.GetRequiredService<EventDispatcher>().Listen<WorkerIdle>(_ => idle.TrySetResult()); provider.GetRequiredService<EventDispatcher>().Listen<WorkerStopping>(_ => stopped++);
        using var cancellation = new CancellationTokenSource(); var worker = provider.GetRequiredService<Worker>(); var daemon = worker.DaemonAsync("database", "default", new WorkerOptions { Sleep = 30, Memory = 0 }, cancellation.Token).AsTask();
        try { await idle.Task.WaitAsync(TimeSpan.FromSeconds(10)); cancellation.Cancel(); Assert.Equal(0, await daemon.WaitAsync(TimeSpan.FromSeconds(10))); Assert.Equal(1, stopped); Assert.Equal(WorkerStopReason.Interrupted, worker.LastStopReason); }
        finally { cancellation.Cancel(); await daemon.WaitAsync(TimeSpan.FromSeconds(10)); }
    }
    [Fact]
    public void LostConnectionDetectorExtendsNativeMessagesAndPreservesNativeDetection()
    {
        var detector = new LostConnectionDetector(); Assert.False(detector.CausedByLostConnection(new Exception("ordinary"))); Assert.True(detector.CausedByLostConnection(new Exception("server has gone away")));
        detector.DetectUsing(error => error.Message == "custom disconnect"); Assert.True(detector.CausedByLostConnection(new Exception("custom disconnect"))); Assert.True(detector.CausedByLostConnection(new Exception("SSL SYSCALL error: EOF detected")));
        detector.DetectUsing(null); Assert.False(detector.CausedByLostConnection(new Exception("custom disconnect")));
    }
    private static SqliteConnection Open() { var db = new SqliteConnection("Data Source=:memory:"); db.Open(); return db; }
    private static IServiceCollection Services(SqliteConnection db, Clock clock) => new ServiceCollection().AddSingleton<TimeProvider>(clock).AddScoped<Recorder>().AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec().RegisterJson<Command>("command"));
    private static DatabaseQueue Queue(IServiceProvider provider) { var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository(); return queue; }
    public sealed class Recorder { public List<string> Values { get; } = []; public Action? OnHandled; }
    public sealed class Command : IShouldQueue { public string Value { get; set; } = ""; public void Handle(Recorder recorder) { recorder.Values.Add(Value); recorder.OnHandled?.Invoke(); } }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = DateTimeOffset.UnixEpoch; public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class AdvancingWorker(IServiceProvider provider, Clock clock, Action? reset = null) : Worker(provider, provider.GetRequiredService<QueueManager>(), provider.GetRequiredService<EventDispatcher>(), provider.GetRequiredService<IQueueExceptionReporter>(), clock, resetScope: reset)
    { public override ValueTask SleepAsync(double seconds, CancellationToken cancellationToken = default) { clock.Now = clock.Now.AddSeconds(seconds); return ValueTask.CompletedTask; } }
}
