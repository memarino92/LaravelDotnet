using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class WorkerTimeoutTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-worker.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) if (row.TryGetProperty("phase", out var phase) && phase.GetString() == "timeouts") yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void NativeTimeoutNotificationsReplay(string source, string expected)
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var events = new EventDispatcher(); var reporter = new Reporter(); var worker = new TestWorker(services, events, reporter);
        var command = new Command { Throw = source == "testTimeoutIsStillHandledWhenNotifyingTheJobFails" }; var job = new Job(command); worker.CurrentJob = job; var count = 0; events.Listen<JobTimedOut>(_ => count++);
        Assert.Throws<Stopped>(() => worker.HandleJobTimeout("default", "queue", job, new WorkerOptions { Timeout = 0 }));
        List<object?[]> assertions = command.Throw ? [["true", reporter.Errors.Single().Message == "Failed to interrupt."], ["same", count]] : [["same", command.Signal]];
        Assert.Equal(1, job.GetterCalls); Assert.Equal(WorkerStopReason.TimedOut, worker.LastStopReason); Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(assertions)), source);
    }
    [Fact]
    public void NonKillingTimeoutStillAppliesFailurePolicyAndEmitsEvent()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var events = new EventDispatcher(); var worker = new TestWorker(services, events, new Reporter()) { KillOnTimeout = false }; var job = new Job(new Command(), fail: true); JobTimedOut? emitted = null; events.Listen<JobTimedOut>(value => emitted = value);
        var error = Assert.Throws<TimeoutExceededException>(() => worker.HandleJobTimeout("default", "queue", job, new WorkerOptions { Timeout = 9 })); Assert.Same(job, error.Job); Assert.True(job.HasFailed); Assert.Same(job, emitted!.Job); Assert.Equal(7, emitted.Timeout); Assert.Null(worker.LastStopReason);
        Assert.Equal(9, Worker.TimeoutForJob(null, new WorkerOptions { Timeout = 9 }));
        Assert.IsAssignableFrom<MaxAttemptsExceededException>(error);
    }
    private sealed class Reporter : IQueueExceptionReporter { public List<Exception> Errors = []; public void Report(Exception error) => Errors.Add(error); }
    private sealed class Command : IInterruptible { public int? Signal; public bool Throw; public void Interrupted(int signal) { if (Throw) throw new Exception("Failed to interrupt."); Signal = signal; } }
    private sealed class Job(Command command, bool fail = false) : QueueJob { public int GetterCalls; public override object GetRunningCommand() { GetterCalls++; return command; } public override int? Timeout => 7; public override bool ShouldFailOnTimeout => fail; }
    private sealed class Stopped : Exception { }
    private sealed class TestWorker(IServiceProvider services, EventDispatcher events, Reporter reporter) : Worker(services, new QueueManager(services), events, reporter)
    { [DoesNotReturn] protected override void TerminateProcess(int status) => throw new Stopped(); }
}
