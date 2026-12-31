using System.Text.Json;
using LaravelDotnet.Bus;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Middleware;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class BatchCancellationReferenceTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-batch-cancellation.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task CancellationMatchesLaravel(string source, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        using var services = new ServiceCollection().BuildServiceProvider();
        if (source == "testJobsAreSkippedOnceBatchIsCancelled")
        {
            foreach (var expected in row.GetProperty("events").EnumerateArray())
            {
                var command = new Command(); command.WithFakeBatch(id: "batch", cancelledAt: expected.GetProperty("cancelled").GetBoolean() ? DateTimeOffset.UtcNow : null);
                var job = new FakeJob();
                await new CallQueuedHandler(services).CallAsync(job, new QueueCommandSerializer().Capture(command));
                Assert.Equal(expected.GetProperty("handled").GetBoolean(), Assert.IsType<Command>(job.ResolvedJob).Handled);
                Assert.Equal(expected.GetProperty("deleted").GetBoolean(), job.IsDeleted); Assert.Equal(expected.GetProperty("released").GetBoolean(), job.IsReleased); Assert.Equal(expected.GetProperty("failed").GetBoolean(), job.HasFailed);
            }
            return;
        }
        var kind = row.GetProperty("kind").GetString()!; var batch = kind == "missing" ? null : new Batch("batch", cancelledAt: kind is "cancelled" or "both" ? DateTimeOffset.UtcNow : null, finishedAt: kind is "finished" or "both" ? DateTimeOffset.UtcNow : null);
        object value = kind == "plain" ? new object() : new CustomBatchCommand(batch, kind == "throw"); var calls = 0;
        var error = await Record.ExceptionAsync(async () =>
        {
            var result = await new SkipIfBatchCancelled().HandleAsync(value, actual => { Assert.Same(value, actual); calls++; return ValueTask.FromResult<object?>(42); }, services);
            Assert.Null(result);
        });
        Assert.Equal(row.GetProperty("nextCalls").GetInt32(), calls); Assert.Equal(row.GetProperty("error").GetString(), error?.Message);
    }
    [Fact]
    public async Task LookupUsesCurrentServicesAfterCaptureAndOnlyCancellationSkips()
    {
        var original = new Command().WithBatchId("batch"); var snapshot = new QueueCommandSerializer().Capture(original);
        var lookup = new Lookup(); using var services = new ServiceCollection().AddSingleton<IBatchLookup>(lookup).BuildServiceProvider();
        foreach (var cancelled in new[] { false, true, false })
        {
            lookup.Value = new LookupBatch("batch", cancelledAt: cancelled ? DateTimeOffset.UtcNow : null, finishedAt: DateTimeOffset.UtcNow);
            var job = new FakeJob(); await new CallQueuedHandler(services).CallAsync(job, snapshot);
            Assert.Equal(!cancelled, Assert.IsType<Command>(job.ResolvedJob).Handled); Assert.True(job.IsDeleted);
        }
        Assert.Equal(6, lookup.Calls);
    }
    [Fact]
    public async Task AwaitsHandlerAndPropagatesOriginalFailures()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var stage = new SkipIfBatchCancelled();
        var completion = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var execution = stage.HandleAsync(new object(), _ => new(completion.Task), services); Assert.False(execution.IsCompleted);
        completion.SetResult(42); Assert.Null(await execution);
        var failure = new InvalidOperationException("next"); Assert.Same(failure, await Record.ExceptionAsync(async () => await stage.HandleAsync(new object(), _ => ValueTask.FromException<object?>(failure), services)));
        var lookupFailure = new InvalidOperationException("lookup"); Assert.Same(lookupFailure, await Record.ExceptionAsync(async () => await stage.HandleAsync(new ThrowingCommand(lookupFailure), _ => throw new Exception("handler ran"), services)));
    }
    [Fact]
    public async Task FakeWinsAndCustomMethodOverridesTheInterfaceLookup()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var command = new Command().WithBatchId("not-registered"); command.WithFakeBatch(cancelledAt: DateTimeOffset.UtcNow);
        Assert.Null(await new SkipIfBatchCancelled().HandleAsync(command, _ => throw new Exception("cancelled handler ran"), services));
        var custom = new OverrideCommand(); var called = false;
        await new SkipIfBatchCancelled().HandleAsync(custom, _ => { called = true; return ValueTask.FromResult<object?>(42); }, services); Assert.True(called);
    }
    private sealed class Command : IBatchable, IInteractsWithQueue, IQueueMiddlewareProvider
    {
        public string? BatchId { get; set; } public BatchFake? FakeBatch { get; set; } public QueueJob? Job { get; set; } public bool Handled { get; private set; }
        public IEnumerable<object?> GetMiddleware() => [new SkipIfBatchCancelled()]; public void Handle() => Handled = true;
    }
    private sealed class CustomBatchCommand(Batch? value, bool fail) { public Batch? Batch() => fail ? throw new InvalidOperationException("lookup") : value; }
    private sealed class ThrowingCommand(Exception error) { public Batch? Batch() => throw error; }
    private sealed class OverrideCommand : IBatchable { public string? BatchId { get; set; } = "unregistered"; public BatchFake? FakeBatch { get; set; } public Batch? Batch() => null; }
    private sealed class LookupBatch(string id, DateTimeOffset? cancelledAt, DateTimeOffset? finishedAt) : Batch(id, cancelledAt: cancelledAt, finishedAt: finishedAt)
    { public override void RecordSuccessfulJob(string jobId) { } }
    private sealed class Lookup : IBatchLookup { public Batch? Value; public int Calls; public Batch? Find(string batchId) { Assert.Equal("batch", batchId); Calls++; return Value; } }
}
