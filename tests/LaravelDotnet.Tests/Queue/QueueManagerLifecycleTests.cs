using System.Text.Json;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class QueueManagerLifecycleTests
{
    [Fact]
    public void NativeLifecycleRegistrationObservationsReplayWithoutResolvingConnections()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var events = new EventDispatcher();
        var manager = new QueueManager(services, events: events); var options = new WorkerOptions(); var job = new Job(); var error = new ApplicationException("failure");
        var delivered = new List<object>();
        manager.Before((Func<JobProcessing, object?>)(value => { delivered.Add(value); return "before"; }));
        manager.After((Func<JobProcessed, object?>)(value => { delivered.Add(value); return "after"; }));
        manager.ExceptionOccurred((Func<JobExceptionOccurred, object?>)(value => { delivered.Add(value); return "exceptionOccurred"; }));
        manager.Looping((Func<Looping, object?>)(value => { delivered.Add(value); return "looping"; }));
        manager.Failing((Func<JobFailed, object?>)(value => { delivered.Add(value); return "failing"; }));
        manager.Starting((Func<WorkerStarting, object?>)(value => { delivered.Add(value); return "starting"; }));
        manager.Stopping((Func<WorkerStopping, object?>)(value => { delivered.Add(value); return "stopping"; }));
        object[] messages = [new JobProcessing("sync", job), new JobProcessed("sync", job), new JobExceptionOccurred("sync", job, error), new Looping("sync", "orders", options), new JobFailed("sync", job, error), new WorkerStarting("sync", "orders", options), new WorkerStopping(0, options, WorkerStopReason.QueueEmpty, 0, null, null, "sync", "orders")];
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-manager.json")));
        var rows = fixture.RootElement.GetProperty("lifecycleHooks").EnumerateArray().ToArray(); Assert.Equal(messages.Length, rows.Length);
        for (var index = 0; index < messages.Length; index++)
        {
            Assert.Equal(rows[index].GetProperty("event").GetString(), messages[index].GetType().Name);
            Assert.Equal(rows[index].GetProperty("responses")[0].GetString(), Assert.Single(events.DispatchEvent(messages[index])));
            Assert.Same(messages[index], delivered[index]); Assert.Equal(rows[index].GetProperty("calls").GetInt32(), delivered.Count(value => ReferenceEquals(value, messages[index])));
        }
        Assert.False(manager.Connected());
        events.Forget<Looping>(); manager.Looping(_ => false);
        Assert.Equal(fixture.RootElement.GetProperty("loopingVeto").GetBoolean(), events.UntilEvent(messages[3]));
    }

    [Fact]
    public void ActionHooksPreserveOrderAndPropagateCallbackExceptions()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var events = new EventDispatcher(); var manager = new QueueManager(services, events: events); var trace = new List<string>();
        manager.Before((Action<JobProcessing>)(_ => trace.Add("first"))); manager.Before((Action<JobProcessing>)(_ => trace.Add("second")));
        events.DispatchEvent(new JobProcessing("sync", new Job())); Assert.Equal(["first", "second"], trace);
        var failure = new ApplicationException("callback"); manager.Failing((Action<JobFailed>)(_ => throw failure));
        Assert.Same(failure, Assert.Throws<ApplicationException>(() => events.DispatchEvent(new JobFailed("sync", new Job(), new Exception()))));
    }

    [Fact]
    public async Task RegisteredHooksObserveRealDaemonSuccessAndFailure()
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open();
        using var root = new ServiceCollection().AddLaravelDatabaseQueue(_ => database, _ => new RegisteredQueueCommandCodec().RegisterJson<Command>("command")).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider; var manager = services.GetRequiredService<QueueManager>();
        var queue = Assert.IsType<DatabaseQueue>(manager.Connection()); queue.CreateRepository(); queue.BulkCommands([new Command(), new Command { ShouldFail = true }]);
        var trace = new List<string>();
        manager.Starting((Action<WorkerStarting>)(_ => trace.Add("starting")));
        manager.Looping((Action<Looping>)(_ => trace.Add("looping")));
        manager.Before((Action<JobProcessing>)(_ => trace.Add("before")));
        manager.After((Action<JobProcessed>)(_ => trace.Add("after")));
        manager.ExceptionOccurred((Action<JobExceptionOccurred>)(value => { Assert.IsType<ApplicationException>(value.Exception); trace.Add("exception"); }));
        manager.Failing((Action<JobFailed>)(value => { Assert.True(value.Job.HasFailed); trace.Add("failed"); }));
        manager.Stopping((Action<WorkerStopping>)(value => { Assert.Equal(WorkerStopReason.QueueEmpty, value.Reason); trace.Add("stopping"); }));
        Assert.Equal(0, await services.GetRequiredService<Worker>().DaemonAsync("database", "default", new WorkerOptions { StopWhenEmpty = true, Sleep = 0, Memory = 0 }));
        Assert.Equal("starting", trace[0]); Assert.Equal("stopping", trace[^1]); Assert.Equal(2, trace.Count(value => value == "before"));
        Assert.Single(trace, value => value == "after"); Assert.Single(trace, value => value == "exception"); Assert.Single(trace, value => value == "failed"); Assert.True(trace.Count(value => value == "looping") >= 2); Assert.Equal(0, queue.TotalSize());
    }

    public sealed class Command : IShouldQueue
    {
        public bool ShouldFail { get; set; }
        public void Handle() { if (ShouldFail) throw new ApplicationException("failure"); }
    }
    private sealed class Job : QueueJob { }
}
