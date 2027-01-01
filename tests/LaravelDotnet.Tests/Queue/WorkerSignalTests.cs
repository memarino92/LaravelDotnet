using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class WorkerSignalTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "worker-signals.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("name").GetString()!, row.GetProperty("withContext").GetBoolean(), row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void NativeRegistrationCallbacksReplay(string name, bool withContext, string expected)
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var events = new EventDispatcher(); var reporter = new Reporter();
        var worker = new Worker(services, new QueueManager(services), events, reporter); var registrar = new Registrar(); var observed = new List<object>();
        WorkerOptions? options = withContext ? new() : null; var connection = withContext ? "database" : null; var queues = withContext ? "high,default" : null;
        void Observe(string type, string? actualConnection, string? actualQueue, WorkerOptions? actualOptions, int? signal = null)
            => observed.Add(new { type, connection = actualConnection, queue = actualQueue, signal, optionsSame = ReferenceEquals(options, actualOptions), shouldQuit = worker.ShouldQuit, paused = worker.Paused });
        events.Listen<WorkerInterrupted>(value => Observe(nameof(WorkerInterrupted), value.ConnectionName, value.Queue, value.WorkerOptions, value.Signal));
        events.Listen<WorkerPausing>(value => Observe(nameof(WorkerPausing), value.ConnectionName, value.Queue, value.WorkerOptions));
        events.Listen<WorkerResuming>(value => Observe(nameof(WorkerResuming), value.ConnectionName, value.Queue, value.WorkerOptions));
        using var registration = worker.RegisterSignals(connection, queues, options, registrar.Register, 12, (PosixSignal)18);
        using var native = JsonDocument.Parse(expected);
        Assert.Equal(native.RootElement.GetProperty("registered").EnumerateArray().Select(value => value.GetInt32()), registrar.Callbacks.Keys.Select(Number));
        var sequence = name == "pause-resume-pause" ? new[] { "SIGUSR2", "SIGCONT", "SIGUSR2" } : [name];
        foreach (var value in sequence) Assert.True(registrar.Raise(value switch { "SIGUSR2" => (PosixSignal)12, "SIGCONT" => (PosixSignal)18, _ => Enum.Parse<PosixSignal>(value) }).Cancel);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(native.RootElement.GetProperty("events").GetRawText()), JsonSerializer.SerializeToNode(observed)));
        Assert.Equal(native.RootElement.GetProperty("shouldQuit").GetBoolean(), worker.ShouldQuit); Assert.Equal(native.RootElement.GetProperty("paused").GetBoolean(), worker.Paused); Assert.Empty(reporter.Errors);
    }
    [Fact]
    public async Task InterruptWakesAnIdleDaemonWithoutEmittingADuplicateTerminationSignal()
    {
        using var database = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"); database.Open();
        using var services = new ServiceCollection().AddLaravelDatabaseQueue(_ => database, _ => new RegisteredQueueCommandCodec()).BuildServiceProvider(); using var scope = services.CreateScope();
        var provider = scope.ServiceProvider; var worker = provider.GetRequiredService<Worker>(); var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository();
        var events = provider.GetRequiredService<EventDispatcher>(); var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var signals = new List<int>();
        events.Listen<WorkerIdle>(_ => idle.TrySetResult()); events.Listen<WorkerInterrupted>(value => signals.Add(value.Signal));
        using var cancellation = new CancellationTokenSource(); var options = new WorkerOptions { Sleep = 120, Timeout = 0, Memory = 0 };
        var running = worker.DaemonAsync("database", "default", options, cancellation.Token).AsTask();
        try
        {
            await idle.Task.WaitAsync(TimeSpan.FromSeconds(10)); worker.Interrupt(2, options, "database", "default");
            Assert.Equal(0, await running.WaitAsync(TimeSpan.FromSeconds(2))); Assert.Equal(WorkerStopReason.Interrupted, worker.LastStopReason); Assert.Equal(new[] { 2 }, signals);
        }
        finally { cancellation.Cancel(); await running.WaitAsync(TimeSpan.FromSeconds(10)); }
    }
    [Fact]
    public void DisposalRemovesAllHandlersAndLateCallbacksCannotMutateTheWorker()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var worker = new Worker(services, new QueueManager(services), new(), new Reporter()); var registrar = new Registrar();
        var registration = worker.RegisterSignals(null, null, null, registrar.Register, 12, (PosixSignal)18); registration.Dispose(); registration.Dispose();
        Assert.Equal(new[] { 4, 3, 2, 1, 0 }, registrar.Disposed); Assert.False(registrar.Raise(PosixSignal.SIGTERM).Cancel); Assert.False(worker.ShouldQuit);
    }
    [Fact]
    public void PartialRegistrationFailureReleasesPreviouslyOwnedHandlers()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var worker = new Worker(services, new QueueManager(services), new(), new Reporter()); var registrar = new Registrar { FailAt = 2 };
        Assert.Same(registrar.Error, Assert.Throws<IOException>(() => worker.RegisterSignals(null, null, null, registrar.Register, 12, (PosixSignal)18)));
        Assert.Equal(new[] { 1, 0 }, registrar.Disposed); Assert.False(registrar.Raise(PosixSignal.SIGQUIT).Cancel);
    }
    [Fact]
    public void CallbackFailuresAreReportedAfterSuppressingDefaultTermination()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var events = new EventDispatcher(); var reporter = new Reporter(); var error = new InvalidOperationException("listener");
        events.Listen<WorkerInterrupted>(_ => throw error); var worker = new Worker(services, new QueueManager(services), events, reporter); var registrar = new Registrar();
        using var registration = worker.RegisterSignals(null, null, null, registrar.Register, 12, (PosixSignal)18);
        Assert.True(registrar.Raise(PosixSignal.SIGTERM).Cancel); Assert.True(worker.ShouldQuit); Assert.Same(error, Assert.Single(reporter.Errors));
    }
    private static int Number(PosixSignal signal) => signal switch { PosixSignal.SIGQUIT => 3, PosixSignal.SIGTERM => 15, PosixSignal.SIGINT => 2, _ => (int)signal };
    private sealed class Reporter : IQueueExceptionReporter { public List<Exception> Errors { get; } = []; public void Report(Exception error) => Errors.Add(error); }
    private sealed class Registrar
    {
        public int? FailAt; public IOException Error { get; } = new("registration");
        public Dictionary<PosixSignal, Action<PosixSignalContext>> Callbacks { get; } = [];
        public List<int> Disposed { get; } = [];
        public IDisposable Register(PosixSignal signal, Action<PosixSignalContext> callback)
        {
            var index = Callbacks.Count; if (index == FailAt) throw Error; Callbacks.Add(signal, callback); return new Owned(() => Disposed.Add(index));
        }
        public PosixSignalContext Raise(PosixSignal signal) { var context = new PosixSignalContext(signal); Callbacks[signal](context); return context; }
    }
    private sealed class Owned(Action dispose) : IDisposable { public void Dispose() => dispose(); }
}
