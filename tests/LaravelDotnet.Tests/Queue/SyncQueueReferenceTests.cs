using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class SyncQueueReferenceTests
{
    private static readonly AsyncLocal<Trace?> Current = new();
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sync-queue.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void DriverMatchesCompleteOriginalLaravelTests(string source, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement; var actual = new List<object?>();
        var trace = new Trace(); Current.Value = trace;
        var dispatcher = new EventDispatcher();
        dispatcher.Listen<JobProcessing>(value => RecordEvent(value, actual)); dispatcher.Listen<JobProcessed>(value => RecordEvent(value, actual));
        dispatcher.Listen<JobExceptionOccurred>(value => RecordEvent(value, actual)); dispatcher.Listen<JobFailed>(value => RecordEvent(value, actual)); dispatcher.Listen<JobAttempted>(value => RecordEvent(value, actual));
        using var services = new ServiceCollection().AddSingleton(trace).AddSingleton(dispatcher).BuildServiceProvider();
        var lifecycle = row.GetProperty("events").EnumerateArray().Any(step => step.GetProperty("op").GetString() == "event" && step.GetProperty("class").GetString() == "JobProcessing");
        var afterCommit = false;
        try
        {
            SyncQueue.CreatePayloadUsing(null);
            foreach (var step in row.GetProperty("events").EnumerateArray())
            {
                switch (step.GetProperty("op").GetString())
                {
                    case "new-queue": afterCommit = step.GetProperty("afterCommit").GetBoolean(); break;
                    case "setup-listener":
                        var phase = step.GetProperty("phase").GetString()!;
                        if (phase == "before") dispatcher.Listen<JobProcessing>(_ => throw new LogicException(phase)); else dispatcher.Listen<JobProcessed>(_ => throw new LogicException(phase));
                        break;
                    case "payload-hook": SyncQueue.CreatePayloadUsing((_, _, _) => new Dictionary<string, object?> { ["data"] = new Dictionary<string, object?> { ["extra"] = "extraValue" } }); break;
                    case "push":
                        var queue = new SyncQueue(services, afterCommit, lifecycle ? dispatcher : null, step.GetProperty("transactions").GetBoolean() ? new RecordingTransactions(actual) : null);
                        var type = typeof(SyncQueueReferenceTests).GetNestedType(step.GetProperty("class").GetString()!, BindingFlags.NonPublic)!;
                        try
                        {
                            var result = step.GetProperty("kind").GetString() == "handler" ? queue.PushHandler(type, JsonData.ConvertJson(step.GetProperty("data")), step.GetProperty("queue").GetString()) : queue.Push(Command(type, step), step.GetProperty("queue").GetString());
                            actual.Add(new { op = "push-result", result });
                        }
                        catch (Exception error) { actual.Add(new { op = "push-error", @class = error.GetType().Name, message = error.Message }); }
                        if (trace.FiredJob is not null) actual.Add(new { op = "fired", job = Snapshot(trace.FiredJob), data = trace.Data });
                        if (trace.Failed is not null) actual.Add(new { op = "failed-callback", value = trace.Failed });
                        break;
                }
            }
            var expected = row.GetProperty("events").EnumerateArray().Where(step => step.GetProperty("op").GetString() is "event" or "push-result" or "push-error" or "fired" or "failed-callback" or "transaction-callback").Select(step => JsonNode.Parse(step.GetRawText())).ToArray();
            var observed = JsonSerializer.SerializeToNode(actual);
            Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(expected), observed), source + "\nExpected: " + JsonSerializer.Serialize(expected) + "\nActual: " + observed);
        }
        finally { SyncQueue.CreatePayloadUsing(null); Current.Value = null; }
    }
    private static object Command(Type type, JsonElement step)
    {
        var command = Activator.CreateInstance(type, nonPublic: true)!;
        if (command is StateSyncCommand state && step.TryGetProperty("mode", out var mode) && mode.GetString() is { } value) state.Mode = value;
        return command;
    }
    private static object Snapshot(QueueJob job)
    {
        var data = job.Payload["data"];
        if (data is Dictionary<string, object?> values && values.TryGetValue("command", out _))
        { values["command"] = "serialized-command"; values["commandName"] = "Illuminate\\Tests\\Queue\\" + ((string)values["commandName"]!).Split('+')[^1]; }
        return new { queue = job.Queue, connection = job.ConnectionName, attempts = job.Attempts, id = job.Id, deleted = job.IsDeleted, released = job.IsReleased, failed = job.HasFailed, data };
    }
    private static void RecordEvent(object message, List<object?> actual)
    {
        var job = (QueueJob)message.GetType().GetProperty("Job")!.GetValue(message)!;
        var duration = message.GetType().GetProperty("Duration")?.GetValue(message);
        var error = message.GetType().GetProperty("Exception")?.GetValue(message) as Exception;
        actual.Add(new { op = "event", @class = message.GetType().Name, job = Snapshot(job), duration = duration is null ? null : "float", exception = error?.GetType().Name, successful = message is JobAttempted attempted ? (bool?)attempted.Successful() : null });
    }
    private sealed class RecordingTransactions(List<object?> actual) : IQueueTransactions
    {
        public object? AddCallback(Func<object?> callback) { actual.Add(new { op = "transaction-callback", kind = "addCallback" }); return null; }
        public void AddCallbackForRollback(Action callback) => actual.Add(new { op = "transaction-callback", kind = "addCallbackForRollback" });
    }
    private class StateSyncCommand : IShouldQueue, IInteractsWithQueue
    {
        public string Mode { get; set; } = "success";
        public QueueJob? Job { get; set; }
        public void Handle()
        {
            Current.Value!.FiredJob = Job; Current.Value.Data = "command-data";
            if (Mode == "release") Job!.Release(10);
            if (Mode is "delete" or "delete-throw") Job!.Delete();
            if (Mode == "fail") Job!.Fail();
            if (Mode is "throw" or "delete-throw" or "failed-throws") throw new LogicException("work");
        }
        public void Failed(Exception? error) { Current.Value!.Failed = error?.Message ?? "manual"; if (Mode == "failed-throws") throw new LogicException("failure-callback"); }
    }
    private sealed class BeforeCommitSyncCommand : StateSyncCommand, IShouldQueueAfterCommit { public bool AfterCommit => false; }
    private sealed class AfterCommitSyncCommand : StateSyncCommand { public bool AfterCommit => true; }
    private sealed class Trace { public QueueJob? FiredJob; public object? Data; public object? Failed; }
    private sealed class SyncQueueTestHandler(Trace trace)
    { public void Fire(QueueJob job, object? data) { trace.FiredJob = job; trace.Data = data; } }
    private sealed class FailingSyncQueueTestHandler(Trace trace)
    { public void Fire(QueueJob job, object? data) => throw new Exception(""); public void Failed() => trace.Failed = true; }
    private sealed class LogicException(string message = "") : Exception(message);
    private sealed class FailingSyncQueueJob : IShouldQueue, IInteractsWithQueue
    {
        public QueueJob? Job { get; set; }
        public void Handle() => throw new LogicException();
        public void Failed() => Current.Value!.Failed = ((Dictionary<string, object?>)Job!.Payload["data"]!)["extra"];
    }
    private sealed class SyncQueueJob : IShouldQueue, IInteractsWithQueue
    {
        public QueueJob? Job { get; set; }
        public void Handle() => throw new LogicException((string)((Dictionary<string, object?>)Job!.Payload["data"]!)["extra"]!);
    }
    private sealed class SyncQueueAfterCommitJob : IInteractsWithQueue
    { public QueueJob? Job { get; set; } public bool AfterCommit => true; public void Handle() { } }
    private sealed class SyncQueueAfterCommitInterfaceJob : IShouldQueueAfterCommit, IInteractsWithQueue
    { public QueueJob? Job { get; set; } public void Handle() { } }
    private sealed class SyncQueueAfterCommitUniqueJob : IShouldBeUnique, IInteractsWithQueue
    { public QueueJob? Job { get; set; } public bool AfterCommit => true; public void Handle() { } }
    private sealed class SyncQueueAfterCommitInterfaceUniqueJob : IShouldBeUnique, IShouldQueueAfterCommit, IInteractsWithQueue
    { public QueueJob? Job { get; set; } public void Handle() { } }
}
