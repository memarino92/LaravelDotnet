using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Middleware;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class QueueControlMiddlewareTests
{
    private static readonly AsyncLocal<Trace?> Current = new();
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-control-middleware.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task BuiltinMiddlewareMatchesEveryOriginalLaravelCase(string source, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        if (source == "factory-evaluation") { await AssertFactoryEvaluation(row); return; }
        var step = row.GetProperty("events")[0];
        var trace = new Trace(); Current.Value = trace;
        using var services = new ServiceCollection().BuildServiceProvider();
        try
        {
            var command = new TestCommand
            {
                Kind = source.Contains("SkipMiddlewareTest", StringComparison.Ordinal) ? "skip" : source.Contains("ReleaseMiddlewareTest", StringComparison.Ordinal) ? "release" : source,
                Condition = step.GetProperty("condition").ValueKind == JsonValueKind.True,
                Closure = step.GetProperty("closure").GetBoolean(), Unless = step.GetProperty("unless").GetBoolean(), ReleaseAfter = step.GetProperty("delay").GetInt64(),
                Throws = row.TryGetProperty("thrown", out var thrown) ? thrown.GetString()! : "InvalidArgumentException",
                Value = row.TryGetProperty("value", out var value) ? value.GetString() : null,
            };
            var job = new FakeJob(); Exception? error = null;
            try { await new CallQueuedHandler(services).CallAsync(job, new QueueCommandSerializer().Capture(command)); }
            catch (Exception failure) { error = failure; }
            var observed = JsonSerializer.SerializeToNode(new
            {
                condition = step.GetProperty("condition").ValueKind == JsonValueKind.Null ? (bool?)null : command.Condition,
                closure = command.Closure, unless = command.Unless, delay = command.ReleaseAfter,
                state = new { deleted = job.IsDeleted, released = job.IsReleased, failed = job.HasFailed, releaseDelay = job.ReleaseDelay, failedWith = job.FailedWith?.GetType().Name },
                handled = command.Kind is "skip" or "release" ? (bool?)trace.Handled : null, error = error?.GetType().Name,
            });
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(step.GetRawText()), observed), source + "\nExpected: " + step + "\nActual: " + observed);
            if (job.HasFailed) Assert.Same(error, job.FailedWith);
        }
        finally { Current.Value = null; }
    }
    private static async Task AssertFactoryEvaluation(JsonElement row)
    {
        var condition = row.GetProperty("condition").GetBoolean(); var calls = 0; var nextCalls = 0;
        Func<bool> callback = () => { calls++; return condition; };
        var unless = row.GetProperty("unless").GetBoolean();
        IQueueMiddleware middleware = row.GetProperty("kind").GetString() == "skip" ? unless ? Skip.Unless(callback) : Skip.When(callback) : unless ? Release.Unless(callback, 7) : Release.When(callback, 7);
        var creationCalls = calls; condition = !condition;
        var command = new TestCommand().WithFakeQueueInteractions(); var results = new List<object?>();
        for (var index = 0; index < 2; index++) results.Add(await middleware.HandleAsync(command, _ => { nextCalls++; return ValueTask.FromResult<object?>(42); }));
        var actual = JsonSerializer.SerializeToNode(new { creationCalls, totalCalls = calls, nextCalls, results, released = command.Job!.IsReleased, releaseDelay = ((FakeJob)command.Job).ReleaseDelay });
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("observed").GetRawText()), actual), "Expected: " + row + "\nActual: " + actual);
    }
    [Fact]
    public async Task FactoriesEvaluateCallbacksOnceAtCreationAndRetainTheirDecision()
    {
        var calls = 0; var condition = true; var command = new TestCommand().WithFakeQueueInteractions(); var nextCalls = 0;
        QueueNext next = _ => { nextCalls++; return ValueTask.FromResult<object?>(42); };
        var skip = Skip.When(() => { calls++; return condition; }); var release = Release.Unless(() => { calls++; return condition; }, 5);
        Assert.Equal(2, calls); condition = false;
        Assert.Equal(false, await skip.HandleAsync(command, next)); Assert.Equal(42, await release.HandleAsync(command, next));
        Assert.Equal(2, calls); Assert.Equal(1, nextCalls); command.AssertNotReleased();
    }
    [Fact]
    public async Task ExceptionFiltersCoverAsyncErrorsAndKeepTheOriginalException()
    {
        var command = new TestCommand().WithFakeQueueInteractions(); var error = new InvalidArgumentException();
        var filter = new FailOnException(typeof(LogicException));
        async ValueTask<object?> Next(object _) { await Task.Yield(); throw error; }
        Assert.Same(error, await Assert.ThrowsAsync<InvalidArgumentException>(() => filter.HandleAsync(command, Next).AsTask()));
        Assert.Same(error, ((FakeJob)command.Job!).FailedWith);
        var seen = false; var predicate = new FailOnException((failure, job) => { Assert.Same(error, failure); Assert.Same(command, job); seen = true; return false; });
        command.WithFakeQueueInteractions();
        Assert.Same(error, await Assert.ThrowsAsync<InvalidArgumentException>(() => predicate.HandleAsync(command, Next).AsTask()));
        Assert.True(seen); command.AssertNotFailed();
    }
    [Fact]
    public async Task FiltersSnapshotTypeListsAndDoNotRunOnSuccess()
    {
        Type[] types = [typeof(LogicException)]; var filter = new FailOnException(types); types[0] = typeof(ArgumentException);
        var command = new TestCommand().WithFakeQueueInteractions(); var error = new InvalidArgumentException();
        await Assert.ThrowsAsync<InvalidArgumentException>(() => filter.HandleAsync(command, _ => throw error).AsTask()); command.AssertFailed();
        var calls = 0; var predicate = new FailOnException((_, _) => { calls++; return true; });
        Assert.Equal(42, await predicate.HandleAsync(command, _ => ValueTask.FromResult<object?>(42))); Assert.Equal(0, calls);
        Assert.Throws<ArgumentException>(() => new FailOnException(typeof(string)));
    }
    [Fact]
    public async Task ReleaseSupportsNegativeAndLargeIntegerDelaysWithoutExecutingNext()
    {
        foreach (var delay in new[] { -5L, 0L, long.MaxValue })
        {
            var command = new TestCommand().WithFakeQueueInteractions();
            Assert.Null(await Release.When(true, delay).HandleAsync(command, _ => throw new InvalidOperationException("next")));
            command.AssertReleased(delay).AssertNotDeleted();
        }
    }
    [Fact]
    public void SyncDriverHonorsSkipAndReleaseWithoutExecutingTheHandler()
    {
        var trace = new Trace(); Current.Value = trace;
        using var services = new ServiceCollection().AddLaravelSyncQueue().BuildServiceProvider();
        try
        {
            var events = services.GetRequiredService<LaravelDotnet.Events.EventDispatcher>(); var jobs = new List<QueueJob>();
            events.Listen<LaravelDotnet.Queue.Events.JobProcessed>(value => jobs.Add(value.Job));
            var queue = services.GetRequiredService<SyncQueue>();
            queue.Push(new TestCommand { Kind = "skip", Condition = true }); queue.Push(new TestCommand { Kind = "release", Condition = true, ReleaseAfter = 30 });
            Assert.False(trace.Handled); Assert.True(jobs[0].IsDeleted); Assert.False(jobs[0].IsReleased); Assert.True(jobs[1].IsReleased); Assert.False(jobs[1].IsDeleted);
        }
        finally { Current.Value = null; }
    }
    private sealed class Trace { public bool Handled; }
    private class LogicException : Exception { }
    private sealed class InvalidArgumentException : LogicException { }
    private sealed class TestCommand : Queueable, IInteractsWithQueue, IQueueMiddlewareProvider
    {
        public QueueJob? Job { get; set; } public string Kind = "skip", Throws = "InvalidArgumentException"; public bool Condition, Closure, Unless; public long ReleaseAfter; public string? Value;
        public IEnumerable<object?> GetMiddleware()
        {
            if (Kind == "skip") return [Closure ? Unless ? Skip.Unless(() => Condition) : Skip.When(() => Condition) : Unless ? Skip.Unless(Condition) : Skip.When(Condition)];
            if (Kind == "release") return [Closure ? Unless ? Release.Unless(() => Condition, ReleaseAfter) : Release.When(() => Condition, ReleaseAfter) : Unless ? Release.Unless(Condition, ReleaseAfter) : Release.When(Condition, ReleaseAfter)];
            return [Kind == "fail-property-values" ? new FailOnException((_, job) => ((TestCommand)job).Value == "abc") : new FailOnException(typeof(InvalidArgumentException))];
        }
        public void Handle() { if (Kind is "skip" or "release") Current.Value!.Handled = true; else if (Throws == "LogicException") throw new LogicException(); else throw new InvalidArgumentException(); }
    }
}
