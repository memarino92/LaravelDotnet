using System.Text.Json;
using System.Text.Json.Nodes;
using System.Transactions;
using LaravelDotnet.Bus;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class DeferredQueueTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "deferred-queue.json")));
        return fixture.RootElement.GetProperty("cases").EnumerateArray().Select(item => new object[] { item.Clone() }).ToArray();
    }

    [Theory, MemberData(nameof(Cases))]
    public async Task NativeConnectorAndLateExecutionBoundaries(JsonElement expected)
    {
        var name = expected.GetProperty("name").GetString()!;
        var afterCommit = name is "after-commit" or "rollback";
        var serializer = new CountingSerializer(); var trace = new Trace();
        using var root = new ServiceCollection().AddSingleton(trace).AddSingleton<IQueueCommandSerializer>(serializer).AddLaravelQueues(options =>
        {
            options.DefaultConnection = "deferred";
            options.ConfigureConnection("deferred", "deferred", new Dictionary<string, object?> { ["after_commit"] = afterCommit });
        }).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        var callbacks = services.GetRequiredService<DeferredCallbackCollection>();
        var queue = Assert.IsType<DeferredQueue>(services.GetRequiredService<QueueManager>().Connection());
        Assert.Equal("deferred", queue.ConnectionName);
        var payloads = 0; var command = new Command { Value = "initial" };
        QueuePayloadHooks.Register((_, _, _) => { payloads++; return new Dictionary<string, object?>(); });
        try
        {
            DeferredCallback? returned = null;
            if (name == "bulk") queue.Bulk(new object[] { command, command }, "mail");
            else if (name == "later") returned = Assert.IsType<DeferredCallback>(queue.Later(new object(), command, "mail"));
            else returned = queue.Push(command, "mail");
            if (name == "always") returned!.RunAlways();
            if (name == "forget") { returned!.WithName("cancelled"); callbacks.Forget("cancelled"); }
            object Snapshot() => new { callbacks = callbacks.Count, payloads, captures = serializer.Captures, handled = trace.Handled.ToArray() };
            var before = Snapshot();
            command.Value = "changed";
            var transaction = afterCommit ? new TransactionScope(TransactionScopeOption.RequiresNew, TransactionScopeAsyncFlowOption.Enabled) : null;
            object afterDrain;
            try
            {
                if (name is "filtered" or "always") await callbacks.InvokeWhenAsync(callback => callback.Always);
                else await callbacks.InvokeAsync();
                afterDrain = Snapshot(); command.Value = "committed";
                if (name == "after-commit") transaction!.Complete();
            }
            finally { transaction?.Dispose(); }
            await services.GetRequiredService<QueueTransactions>().Completion;
            var observed = new { name, returnedCallback = returned is not null, before, afterDrain, afterTransaction = Snapshot(), size = queue.Size("mail"), pop = queue.Pop("mail"), raw = queue.PushRaw("invalid", "mail") };
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(observed)));
        }
        finally { QueuePayloadHooks.Register(null); }
    }

    [Theory]
    [InlineData("deferred")]
    [InlineData("requests")]
    public async Task BusUsesDeferredConnectionAndNestedWorkRunsInTheSameDrain(string connection)
    {
        var trace = new Trace();
        using var root = new ServiceCollection().AddSingleton(trace).AddLaravelQueues(options => { options.DefaultConnection = connection; options.ConfigureConnection(connection, "deferred"); }).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        var attempted = new List<string?>(); services.GetRequiredService<EventDispatcher>().Listen<JobAttempted>(value => attempted.Add(value.ConnectionName));
        var result = services.GetRequiredService<BusDispatcher>().Dispatch(new NestedCommand());
        Assert.IsType<DeferredCallback>(result); Assert.Empty(trace.Handled);
        await services.GetRequiredService<DeferredCallbackCompletion>().AfterResponseAsync(200);
        Assert.Equal(new[] { "job", "nested" }, trace.Handled); Assert.Equal(new[] { connection }, attempted);
        Assert.Equal(0, services.GetRequiredService<DeferredCallbackCollection>().Count);
    }

    [Fact]
    public async Task DeferredJobFailureIsReportedAndDoesNotStopFollowingJobs()
    {
        var errors = new List<Exception>(); var trace = new Trace();
        using var root = new ServiceCollection().AddSingleton(trace).AddScoped(_ => new DeferredCallbackCollection(errors.Add)).AddLaravelQueues(options => options.DefaultConnection = "deferred").BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider; var bus = services.GetRequiredService<BusDispatcher>();
        bus.Dispatch(new FailingCommand()); bus.Dispatch(new Command { Value = "after" });
        await services.GetRequiredService<DeferredCallbackCollection>().InvokeAsync();
        Assert.Equal("deferred job failed", Assert.Single(errors).Message); Assert.Equal(new[] { "after" }, trace.Handled);
    }

    private sealed class Trace { public List<string> Handled { get; } = []; }
    private sealed class Command : IShouldQueue { public string Value { get; set; } = ""; public void Handle(Trace trace) => trace.Handled.Add(Value); }
    private sealed class NestedCommand : IShouldQueue
    { public void Handle(Trace trace, DeferredCallbackCollection callbacks) { trace.Handled.Add("job"); callbacks.Defer(() => trace.Handled.Add("nested")); } }
    private sealed class FailingCommand : IShouldQueue { public void Handle() => throw new InvalidOperationException("deferred job failed"); }
    private sealed class CountingSerializer : IQueueCommandSerializer
    {
        public int Captures;
        public IQueueCommandSnapshot Capture(object command) { Captures++; return new QueueCommandSerializer().Capture(command); }
    }
}
