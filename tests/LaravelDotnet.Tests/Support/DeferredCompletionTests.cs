using System.Text.Json;
using LaravelDotnet.Bus;
using LaravelDotnet.Events;
using LaravelDotnet.Http;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class DeferredCompletionTests
{
    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "deferred-completion.json")));

    [Theory]
    [InlineData("test_deferred_callback_is_not_discarded_by_sync_job")]
    [InlineData("test_callbacks_deferred_within_a_deferred_callback_are_invoked")]
    public async Task OriginalIntegrationCasesRunThroughRealHttpCompletion(string source)
    {
        using var fixture = Fixture();
        var expected = fixture.RootElement.GetProperty("cases").EnumerateArray().Single(item => item.GetProperty("source").GetString() == source);
        var builder = WebApplication.CreateSlimBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0"); builder.Logging.ClearProviders();
        builder.Services.AddLaravelQueues(); builder.Services.AddSingleton<Trace>();
        await using var app = builder.Build(); app.UseLaravelDeferredCallbacks();
        var completed = new TaskCompletionSource<string[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        app.MapGet("/test", (HttpContext context) =>
        {
            var callbacks = context.RequestServices.GetRequiredService<DeferredCallbackCollection>();
            if (source == "test_deferred_callback_is_not_discarded_by_sync_job")
            {
                callbacks.Defer(() => completed.SetResult(["executed"]));
                context.RequestServices.GetRequiredService<BusDispatcher>().Dispatch(new NoopCommand());
                Assert.False(completed.Task.IsCompleted);
                Assert.Equal(1, callbacks.Count);
            }
            else
            {
                var trace = new List<string>();
                callbacks.Defer(() => { trace.Add("first"); callbacks.Defer(() => { trace.Add("second"); completed.SetResult(trace.ToArray()); }); });
            }
            return "ok";
        });
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()), Timeout = TimeSpan.FromSeconds(10) };
        Assert.Equal("ok", await client.GetStringAsync("/test"));
        var actual = await completed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var assertion = expected.GetProperty("assertions")[0];
        if (assertion[0].GetString() == "true")
        {
            Assert.True(assertion[1].GetBoolean()); Assert.Equal(new[] { "executed" }, actual);
            Assert.Equal(1, app.Services.GetRequiredService<Trace>().Handled);
        }
        else Assert.Equal(assertion[1].EnumerateArray().Select(item => item.GetString()), actual);
    }

    public static IEnumerable<object[]> Policies()
    {
        using var fixture = Fixture();
        return fixture.RootElement.GetProperty("policies").EnumerateArray().Select(item => new object[] { item.Clone() }).ToArray();
    }

    [Theory, MemberData(nameof(Policies))]
    public async Task NativeCompletionPolicyVectors(JsonElement expected)
    {
        using var root = new ServiceCollection().AddLaravelQueues().BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        services.GetRequiredService<QueueManager>().Connection("sync"); // Initialize scoped lifecycle listeners.
        var callbacks = services.GetRequiredService<DeferredCallbackCollection>(); var trace = new List<string>();
        callbacks.Defer(() => trace.Add("normal"), "normal"); callbacks.Defer(() => trace.Add("always"), "always", true);
        var completion = services.GetRequiredService<DeferredCallbackCompletion>(); var arguments = expected.GetProperty("arguments");
        switch (arguments[0].GetString())
        {
            case "response": await completion.AfterResponseAsync(arguments[1].GetInt32()); break;
            case "command": await completion.AfterCommandAsync(arguments[1].GetInt32(), arguments[2].GetBoolean()); break;
            case "job":
                var job = new StubJob(); if (arguments[3].GetBoolean()) job.MarkAsFailed();
                services.GetRequiredService<EventDispatcher>().DispatchEvent(new JobAttempted(arguments[1].GetString(), job, arguments[2].GetBoolean() ? new InvalidOperationException("job failed") : null)); break;
            default: throw new InvalidOperationException();
        }
        Assert.Equal(expected.GetProperty("trace").EnumerateArray().Select(item => item.GetString()), trace);
        Assert.Equal(expected.GetProperty("remaining").GetInt32(), callbacks.Count);
    }

    [Fact]
    public async Task WorkerDrainsAsyncCallbacksAndScopesDoNotShareRegistrations()
    {
        using var root = new ServiceCollection().AddLaravelQueues().BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); using var other = root.CreateScope(); var services = scope.ServiceProvider;
        var callbacks = services.GetRequiredService<DeferredCallbackCollection>(); var trace = new List<string>();
        var job = new CallbackJob(callbacks, trace);
        await services.GetRequiredService<Worker>().ProcessAsync("database", job);
        Assert.Equal(new[] { "job", "async", "nested" }, trace); Assert.Equal(0, callbacks.Count);
        other.ServiceProvider.GetRequiredService<DeferredCallbackCollection>().Defer(() => trace.Add("other"));
        await callbacks.InvokeAsync(); Assert.DoesNotContain("other", trace);
        await other.ServiceProvider.GetRequiredService<DeferredCallbackCollection>().InvokeAsync(); Assert.Equal("other", trace[^1]);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(500)]
    public async Task HttpCompletionReadsTheFinalFailureStatusAndRunsOnlyAlwaysCallbacks(int statusCode)
    {
        var builder = WebApplication.CreateSlimBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0"); builder.Logging.ClearProviders();
        builder.Services.AddLaravelDeferredCallbacks();
        await using var app = builder.Build(); app.UseLaravelDeferredCallbacks();
        var completed = new TaskCompletionSource<string[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        app.MapGet("/test", (HttpContext context) =>
        {
            var trace = new List<string>(); var callbacks = context.RequestServices.GetRequiredService<DeferredCallbackCollection>();
            callbacks.Defer(() => trace.Add("discarded"));
            callbacks.Defer(async () => { await Task.Yield(); trace.Add("always"); }, always: true);
            callbacks.Defer(() => completed.SetResult(trace.ToArray()), always: true);
            context.Response.StatusCode = statusCode;
        });
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()), Timeout = TimeSpan.FromSeconds(10) };
        using var response = await client.GetAsync("/test"); Assert.Equal(statusCode, (int)response.StatusCode);
        Assert.Equal(new[] { "always" }, await completed.Task.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void SynchronousJobEventsAwaitAsyncCallbacksWithoutCapturingTheBlockedCallerContext()
    {
        using var root = new ServiceCollection().AddLaravelQueues().BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        services.GetRequiredService<Worker>();
        var called = false;
        services.GetRequiredService<DeferredCallbackCollection>().Defer(async () => { await Task.Yield(); called = true; });
        var previous = SynchronizationContext.Current; var guarded = new GuardedContext();
        try
        {
            SynchronizationContext.SetSynchronizationContext(guarded);
            services.GetRequiredService<EventDispatcher>().DispatchEvent(new JobAttempted("database", new StubJob()));
            Assert.True(called); Assert.Same(guarded, SynchronizationContext.Current);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    private sealed class StubJob : QueueJob { }
    private sealed class GuardedContext : SynchronizationContext
    { public override void Post(SendOrPostCallback callback, object? state) => throw new InvalidOperationException("A callback captured its blocked caller context."); }
    private sealed class Trace { public int Handled; }
    private sealed class NoopCommand : IShouldQueue { public void Handle(Trace trace) => trace.Handled++; }
    private sealed class CallbackJob(DeferredCallbackCollection callbacks, List<string> trace) : QueueJob
    {
        public override ValueTask FireAsync(IServiceProvider services)
        {
            trace.Add("job");
            callbacks.Defer(async () => { await Task.Yield(); trace.Add("async"); callbacks.Defer(() => trace.Add("nested")); });
            return ValueTask.CompletedTask;
        }
    }
}
