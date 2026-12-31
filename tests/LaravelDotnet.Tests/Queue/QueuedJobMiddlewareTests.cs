using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Bus;
using LaravelDotnet.Pipeline;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class QueuedJobMiddlewareTests
{
    private static readonly AsyncLocal<Trace?> Current = new();
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queued-job-middleware.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task MiddlewareMatchesPinnedLaravel(string source, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var trace = new Trace(); Current.Value = trace;
        using var services = new ServiceCollection().AddSingleton<IUniqueJobLock>(new Locks(trace)).BuildServiceProvider();
        try
        {
            object command; var original = source.StartsWith("test", StringComparison.Ordinal);
            if (original)
            {
                if (source == "testJobCanBeDispatched") command = new OriginalCommand();
                else
                {
                    var job = new OriginalWithMiddleware();
                    if (source.EndsWith("OnDispatch", StringComparison.Ordinal)) job.Through(new DispatchMiddleware());
                    command = job;
                }
            }
            else
            {
                var job = row.TryGetProperty("kind", out var kind) ? kind.GetString() == "unique" ? (MiddlewareCommand)new UniqueCommand() : new UntilProcessingCommand() : new MiddlewareCommand();
                job.Mode = row.GetProperty("mode").GetString()!;
                job.Provided = source == "middleware-values" ? ["provided"] : [];
                job.Through(row.GetProperty("stages").EnumerateArray().Select(value => (object?)new OrderedMiddleware(value.GetString()!)).ToArray());
                if (row.TryGetProperty("owner", out var owner)) job.UniqueLockOwner = owner.GetString()!;
                command = job;
            }
            var context = new FakeJob { AttemptCount = row.TryGetProperty("attempts", out var attempts) ? attempts.GetInt32() : 1 };
            Exception? error = null;
            var handler = new CallQueuedHandler(services); var snapshot = new QueueCommandSerializer().Capture(command);
            try { await handler.CallAsync(context, snapshot); }
            catch (Exception failure) { error = failure; }
            if (row.TryGetProperty("invokeFailure", out _)) await handler.FailedAsync(snapshot, error, context);
            var observed = JsonSerializer.SerializeToNode(new[] { new
            {
                state = new { deleted = context.IsDeleted, released = context.IsReleased, failed = context.HasFailed, delay = context.ReleaseDelay, failedWith = context.FailedWith?.Message },
                handled = original ? (bool?)trace.Handled : null,
                middlewareMatched = original && command is OriginalWithMiddleware ? (bool?)trace.MiddlewareMatched : null,
                dispatchMiddleware = trace.DispatchMiddleware, trace = trace.Messages,
                error = error is LogicException ? "LogicException" : error?.GetType().Name, message = error?.Message,
            } });
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("observed").GetRawText()), observed), source + "\nExpected: " + row.GetProperty("observed") + "\nActual: " + observed);
        }
        finally { Current.Value = null; }
    }
    [Fact]
    public void SyncDriverWaitsForAsyncMiddlewareAndInjectsMappedHandlerContext()
    {
        var trace = new Trace();
        using var services = new ServiceCollection().AddSingleton(trace).AddLaravelSyncQueue().AddLaravelBus(options => options.Map<AsyncCommand, AsyncHandler>()).BuildServiceProvider();
        services.GetRequiredService<LaravelDotnet.Events.EventDispatcher>().Listen<JobProcessed>(_ => trace.Messages.Add("processed"));
        var command = new AsyncCommand(); command.Through(typeof(AsyncMiddleware));
        services.GetRequiredService<SyncQueue>().Push(command);
        Assert.Equal(new[] { "async-before", "async-handler", "async-after", "processed" }, trace.Messages);
        Assert.NotNull(trace.Job); Assert.True(trace.Job.IsDeleted); Assert.Null(command.Job);
    }
    [Fact]
    public async Task SynchronousPipeAdaptersWaitForAsyncDestinationsAndPreserveResults()
    {
        var trace = new Trace();
        using var services = new ServiceCollection().AddSingleton(trace).BuildServiceProvider();
        var command = new AsyncCommand();
        command.Through((Pipe<object?>)((value, next) => { trace.Messages.Add("before"); var result = next(value); Assert.Equal(42, result); trace.Messages.Add("after"); return result; }));
        var bus = new BusDispatcher(services).Map<AsyncCommand, AsyncHandler>(); var job = new FakeJob();
        // A direct snapshot keeps the trace reference for this adapter test.
        await new CallQueuedHandler(services, bus).CallAsync(job, new DirectSnapshot(command));
        Assert.Equal(new[] { "before", "async-handler", "after" }, trace.Messages); Assert.True(job.IsDeleted);
    }
    [Fact]
    public void LiveUntilProcessingFailureDoesNotReleaseTheLockTwice()
    {
        var trace = new Trace(); Current.Value = trace;
        using var services = new ServiceCollection().AddSingleton<IUniqueJobLock>(new Locks(trace)).AddLaravelSyncQueue().BuildServiceProvider();
        try
        {
            Assert.Throws<LogicException>(() => services.GetRequiredService<SyncQueue>().Push(new UntilProcessingCommand { Mode = "throw" }));
            Assert.Equal(new[] { "unique-release", "handle", "failed:work" }, trace.Messages);
        }
        finally { Current.Value = null; }
    }
    [Fact]
    public async Task AsyncVoidHandlersReturnNullThroughMiddleware()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var command = new VoidCommand();
        command.Through((QueueMiddleware)(async (value, next) => { Assert.Null(await next(value)); return null; }));
        var job = new FakeJob(); await new CallQueuedHandler(services).CallAsync(job, new DirectSnapshot(command));
        Assert.True(job.IsDeleted);
    }
    private sealed class VoidCommand : Queueable { public async Task Handle() => await Task.Yield(); }
    [Fact]
    public async Task InvalidMiddlewareFailsBeforeHandlerExecution()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var command = new OriginalWithMiddleware(); command.Through(new object()); var job = new FakeJob();
        Current.Value = new Trace();
        try { await Assert.ThrowsAsync<InvalidOperationException>(() => new CallQueuedHandler(services).CallAsync(job, new DirectSnapshot(command)).AsTask()); Assert.False(job.IsDeleted); }
        finally { Current.Value = null; }
    }
    private sealed class DirectSnapshot(object command) : IQueueCommandSnapshot { public Type CommandType => command.GetType(); public string Body => "test"; public object Restore() => command; }
    private sealed class Trace { public List<string> Messages = []; public bool Handled, MiddlewareMatched, DispatchMiddleware; public QueueJob? Job; }
    private sealed class Locks(Trace trace) : IUniqueJobLock { public void Release(object command) => trace.Messages.Add("unique-release"); }
    private sealed class LogicException(string message) : Exception(message);
    private sealed class OriginalCommand : IInteractsWithQueue { public QueueJob? Job { get; set; } public void Handle() => Current.Value!.Handled = true; }
    private abstract class OriginalBase : IQueueMiddlewareProvider { public IEnumerable<object?> GetMiddleware() => [new ProvidedMiddleware()]; }
    private sealed class OriginalWithMiddleware : OriginalBase, IInteractsWithQueue
    {
        public QueueJob? Job { get; set; } public object?[] Middleware { get; private set; } = [];
        public void Through(object stage) => Middleware = [stage]; public void Handle() => Current.Value!.Handled = true;
    }
    private sealed class ProvidedMiddleware : IQueueMiddleware { public ValueTask<object?> HandleAsync(object command, QueueNext next) { Current.Value!.MiddlewareMatched = command is OriginalWithMiddleware; return next(command); } }
    private sealed class DispatchMiddleware : IQueueMiddleware { public ValueTask<object?> HandleAsync(object command, QueueNext next) { Current.Value!.DispatchMiddleware = true; return next(command); } }
    private class MiddlewareCommand : Queueable, IQueueMiddlewareProvider, IInteractsWithQueue
    {
        public QueueJob? Job { get; set; } public string Mode = "handle"; public string[] Provided = [];
        public IEnumerable<object?> GetMiddleware() => Provided.Select(value => new OrderedMiddleware(value));
        public void Failed(Exception error) => Current.Value!.Messages.Add("failed:" + error.Message);
        public void Handle() { Current.Value!.Messages.Add("handle"); if (Mode == "release") this.Release(10); if (Mode == "fail") this.Fail("work"); if (Mode == "throw") throw new LogicException("work"); }
    }
    private sealed class UniqueCommand : MiddlewareCommand, IShouldBeUnique { }
    private sealed class UntilProcessingCommand : MiddlewareCommand, IShouldBeUniqueUntilProcessing { }
    private sealed class OrderedMiddleware(string mode) : IQueueMiddleware
    {
        public async ValueTask<object?> HandleAsync(object command, QueueNext next)
        {
            Current.Value!.Messages.Add("before:" + mode); var job = (MiddlewareCommand)command;
            if (mode == "stop") return null; if (mode == "release") { job.Release(5); return null; }
            if (mode == "fail") { job.Fail("middleware"); return null; } if (mode == "throw") throw new LogicException("middleware");
            try { return await next(command); } finally { Current.Value!.Messages.Add("after:" + mode); }
        }
    }
    private sealed class AsyncCommand : Queueable, IShouldQueue, IInteractsWithQueue { public QueueJob? Job { get; set; } }
    private sealed class AsyncHandler(Trace trace) : IInteractsWithQueue
    {
        public QueueJob? Job { get; set; } public async Task<int> Handle(AsyncCommand command) { await Task.Yield(); Assert.Same(command.Job, Job); trace.Job = Job; trace.Messages.Add("async-handler"); return 42; }
    }
    private sealed class AsyncMiddleware(Trace trace) : IQueueMiddleware
    {
        public async ValueTask<object?> HandleAsync(object command, QueueNext next) { await Task.Yield(); trace.Messages.Add("async-before"); var result = await next(command); trace.Messages.Add("async-after"); return result; }
    }
}
