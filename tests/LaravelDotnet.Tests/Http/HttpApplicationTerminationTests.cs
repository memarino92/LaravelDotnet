using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Bus;
using LaravelDotnet.Events;
using LaravelDotnet.Http;
using LaravelDotnet.Queue;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Http;

public class HttpApplicationTerminationTests
{
    public static IEnumerable<object[]> Cases() => FixtureCases("cases");
    public static IEnumerable<object[]> Policies() => FixtureCases("dispatchPolicies");
    private static IEnumerable<object[]> FixtureCases(string property)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "http-application-termination.json")));
        return fixture.RootElement.GetProperty(property).EnumerateArray().Select(item => new object[] { item.Clone() }).ToArray();
    }

    [Theory, MemberData(nameof(Cases))]
    public async Task NativeKernelAndApplicationOrderingRunsAtHttpCompletion(JsonElement expected)
    {
        var name = expected.GetProperty("name").GetString()!; var trace = new Trace();
        var builder = WebApplication.CreateSlimBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0"); builder.Logging.ClearProviders();
        builder.Services.AddSingleton(trace).AddSingleton<IQueueExceptionReporter>(new Reporter(trace)).AddLaravelQueues();
        await using var app = builder.Build(); app.UseLaravelDeferredCallbacks();
        var completed = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        app.MapGet("/test", (HttpContext context) =>
        {
            var services = context.RequestServices;
            services.GetRequiredService<EventDispatcher>().Listen<Terminating>(_ => trace.Events.Add("terminating"));
            var callbacks = services.GetRequiredService<DeferredCallbackCollection>();
            callbacks.Defer(() => trace.Events.Add("deferred")); callbacks.Defer(() => trace.Events.Add("always"), always: true);
            var command = new Command { Value = "initial", Fail = name == "failing-job", Defer = name == "late-defer" };
            services.GetRequiredService<BusDispatcher>().Pending(command).AfterResponse().Dispatch(); command.Value = "after-response";
            var termination = services.GetRequiredService<BatchTermination>();
            var before = trace.Events.ToArray();
            termination.Register(() =>
            {
                trace.Events.Add("application");
                if (name == "nested-termination") termination.Register(() => trace.Events.Add("nested-application"));
                termination.Register(() => completed.SetResult(new { name, before, trace = trace.Events.ToArray(), remainingDeferred = callbacks.Count }));
            });
            context.Response.StatusCode = name == "failure-response" ? 500 : 200;
            return "ok";
        });
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()), Timeout = TimeSpan.FromSeconds(10) };
        using var response = await client.GetAsync("/test"); Assert.Equal(name == "failure-response" ? 500 : 200, (int)response.StatusCode);
        var observed = await completed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(observed)));
    }

    [Theory, MemberData(nameof(Policies))]
    public void NativeBusDispatchSwitchesAndHandlerSelection(JsonElement expected)
    {
        var trace = new Trace(); var name = expected.GetProperty("name").GetString()!;
        using var root = new ServiceCollection().AddSingleton(trace).AddSingleton<IQueueExceptionReporter>(new Reporter(trace)).AddLaravelBus().BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider; var bus = services.GetRequiredService<BusDispatcher>();
        if (name != "explicit-handler") Assert.Same(bus, bus.WithoutDispatchingAfterResponses());
        bus.DispatchAfterResponse(new PlainCommand { Fail = name == "disabled-failure" }, name.Contains("handler", StringComparison.Ordinal) ? new ExplicitHandler(trace) : null);
        if (name == "reenabled") { Assert.Same(bus, bus.WithDispatchingAfterResponses()); bus.DispatchAfterResponse(new PlainCommand { Value = "second" }); }
        var before = trace.Events.ToArray(); services.GetRequiredService<BatchTermination>().Terminate();
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(new { name, before, trace = trace.Events })));
    }

    [Fact]
    public void AsyncPlainCommandsCompleteBeforeTerminationContinuesWithoutCapturingTheCallerContext()
    {
        var trace = new Trace();
        using var root = new ServiceCollection().AddSingleton(trace).AddLaravelBus().BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        services.GetRequiredService<BusDispatcher>().DispatchAfterResponse(new AsyncCommand());
        services.GetRequiredService<BatchTermination>().Register(() => trace.Events.Add("after"));
        var previous = SynchronizationContext.Current; var guarded = new GuardedContext();
        try
        {
            SynchronizationContext.SetSynchronizationContext(guarded); services.GetRequiredService<BatchTermination>().Terminate();
            Assert.Same(guarded, SynchronizationContext.Current);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        Assert.Equal(new[] { "async", "after" }, trace.Events);
    }

    [Fact]
    public void FatalAllocationErrorsPropagateInsteadOfBeingReportedAndSuppressed()
    {
        var trace = new Trace();
        using var root = new ServiceCollection().AddSingleton(trace).AddSingleton<IQueueExceptionReporter>(new Reporter(trace)).AddLaravelBus().BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider; var error = new OutOfMemoryException("synthetic");
        services.GetRequiredService<BusDispatcher>().DispatchAfterResponse((Func<object?>)(() => throw error));
        Assert.Same(error, Assert.Throws<OutOfMemoryException>(() => services.GetRequiredService<BatchTermination>().Terminate()));
        Assert.Empty(trace.Events);
    }

    [Fact]
    public void BusOnlyHostsReportAfterResponseFailuresThroughLogging()
    {
        var logger = new CaptureLogger(); var error = new InvalidOperationException("plain failure"); var continued = false;
        using var root = new ServiceCollection().AddSingleton<ILogger<BusDispatcher>>(logger).AddLaravelBus().BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        services.GetRequiredService<BusDispatcher>().DispatchAfterResponse((Func<object?>)(() => throw error));
        services.GetRequiredService<BatchTermination>().Register(() => continued = true);
        services.GetRequiredService<BatchTermination>().Terminate();
        Assert.Same(error, Assert.Single(logger.Errors)); Assert.True(continued);
    }

    [Fact]
    public async Task GenericApplicationCallbackFailuresPropagateAndStopTermination()
    {
        var trace = new Trace(); var error = new InvalidOperationException("application failed");
        using var root = new ServiceCollection().AddSingleton<IQueueExceptionReporter>(new Reporter(trace)).AddLaravelQueues().BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        services.GetRequiredService<BatchTermination>().Register(() => throw error);
        services.GetRequiredService<BatchTermination>().Register(() => trace.Events.Add("unreachable"));
        Assert.Same(error, await Assert.ThrowsAsync<InvalidOperationException>(async () => await services.GetRequiredService<HttpApplicationTermination>().TerminateAsync(200)));
        Assert.Empty(trace.Events);
    }

    [Fact]
    public async Task PendingBatchesDispatchAtApplicationTerminationAfterDeferredCallbacks()
    {
        var trace = new Trace(); var queue = new CaptureQueue(trace);
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open();
        using var root = new ServiceCollection().AddLaravelBatches().AddLaravelDeferredCallbacks().AddLaravelBus(options => options.QueueResolver = (_, _) => queue)
            .AddScoped<IBatchRepository>(provider => new SqliteBatchRepository(database, services: provider)).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        ((SqliteBatchRepository)services.GetRequiredService<IBatchRepository>()).CreateRepository();
        services.GetRequiredService<EventDispatcher>().Listen<Terminating>(_ => trace.Events.Add("terminating"));
        services.GetRequiredService<EventDispatcher>().Listen<LaravelDotnet.Bus.Events.BatchDispatched>(_ => trace.Events.Add("dispatched"));
        services.GetRequiredService<DeferredCallbackCollection>().Defer(() => trace.Events.Add("deferred"));
        var batch = services.GetRequiredService<BusDispatcher>().Batch([new BatchCommand()]).DispatchAfterResponse();
        services.GetRequiredService<BatchTermination>().Register(() => trace.Events.Add("application"));
        Assert.Empty(queue.Commands); Assert.Equal(0, batch.TotalJobs);
        await services.GetRequiredService<HttpApplicationTermination>().TerminateAsync(200);
        Assert.Equal(batch.Id, Assert.IsType<BatchCommand>(Assert.Single(queue.Commands)).BatchId);
        Assert.Equal(1, batch.Fresh()!.TotalJobs);
        Assert.Equal(new[] { "terminating", "deferred", "bulk", "dispatched", "application" }, trace.Events);
    }

    private sealed class Trace { public List<string> Events { get; } = []; }
    private sealed class Reporter(Trace trace) : IQueueExceptionReporter { public void Report(Exception error) => trace.Events.Add("reported: " + error.Message); }
    private sealed class Command : Queueable, IShouldQueue
    {
        public string Value { get; set; } = ""; public bool Fail { get; set; } public bool Defer { get; set; }
        public void Handle(Trace trace, DeferredCallbackCollection callbacks)
        {
            trace.Events.Add(Value); if (Defer) callbacks.Defer(() => trace.Events.Add("late-deferred"));
            if (Fail) throw new InvalidOperationException("after-response failed");
        }
    }
    private sealed class PlainCommand
    {
        public string Value { get; set; } = "default"; public bool Fail { get; set; }
        public void Handle(Trace trace) { trace.Events.Add(Value); if (Fail) throw new InvalidOperationException("after-response failed"); }
    }
    private sealed class ExplicitHandler(Trace trace) { public void Handle(PlainCommand command) => trace.Events.Add("explicit-handler"); }
    private sealed class AsyncCommand { public async Task Handle(Trace trace) { await Task.Yield(); trace.Events.Add("async"); } }
    private sealed class GuardedContext : SynchronizationContext
    { public override void Post(SendOrPostCallback callback, object? state) => throw new InvalidOperationException("A command captured its blocked caller context."); }
    private sealed class BatchCommand : Queueable, IBatchable, IShouldQueue { public string? BatchId { get; set; } public BatchFake? FakeBatch { get; set; } }
    private sealed class CaptureQueue(Trace trace) : IQueue
    {
        public List<object> Commands { get; } = [];
        public object? Push(object command, string? queue = null) { Commands.Add(command); return null; }
        public object? Later(object delay, object command, string? queue = null) => Push(command, queue);
        public void Bulk(IReadOnlyList<object> commands, string? queue = null) { trace.Events.Add("bulk"); Commands.AddRange(commands); }
    }
    private sealed class CaptureLogger : ILogger<BusDispatcher>
    {
        public List<Exception> Errors { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? error, Func<TState, Exception?, string> formatter)
        { if (level == LogLevel.Error && error is not null) Errors.Add(error); }
    }
}
