using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Bus;
using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Bus;

public sealed class BatchJobReferenceTests
{
    private static readonly TimeProvider Clock = new FixedClock();
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "batch-job-references.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void BatchReferencesAndFakesMatchLaravel(string source, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        if (source == "fake-keyed-jobs")
        {
            var jobs = new LaravelDotnet.Support.PhpValueArray { ["first"] = "a", [4] = "b" }; var batch = new BatchFake("keyed", clock: Clock); batch.Add(jobs);
            AssertJson(row.GetProperty("added"), batch.Added); Assert.Equal(row.GetProperty("total").GetInt64(), batch.TotalJobs); Assert.Equal(row.GetProperty("pending").GetInt64(), batch.PendingJobs); return;
        }
        if (source == "batch-status-values")
        {
            var batch = new BatchFake("status", totalJobs: row.GetProperty("total").GetInt64(), pendingJobs: row.GetProperty("pending").GetInt64(), failedJobs: row.GetProperty("failed").GetInt64(), clock: Clock);
            Assert.Equal(row.GetProperty("processed").GetInt64(), batch.ProcessedJobs()); Assert.Equal(row.GetProperty("progress").GetInt64(), batch.Progress());
            Assert.Equal(row.GetProperty("hasFailures").GetBoolean(), batch.HasFailures()); Assert.Equal(row.GetProperty("finished").GetBoolean(), batch.Finished());
            Assert.Equal(row.GetProperty("cancelled").GetBoolean(), batch.Cancelled()); Assert.Equal(row.GetProperty("canceled").GetBoolean(), batch.Canceled()); return;
        }
        if (source == "batch-option-values")
        {
            var option = Decode(row.GetProperty("option")); var batch = new Batch("options", options: new Dictionary<string, object?> { ["allowFailures"] = option, ["progress"] = option, ["then"] = option, ["catch"] = option, ["failure"] = option, ["finally"] = option }, clock: Clock);
            Assert.Equal(row.GetProperty("allowsFailures").GetBoolean(), batch.AllowsFailures()); Assert.Equal(row.GetProperty("progress").GetBoolean(), batch.HasProgressCallbacks()); Assert.Equal(row.GetProperty("then").GetBoolean(), batch.HasThenCallbacks());
            Assert.Equal(row.GetProperty("catch").GetBoolean(), batch.HasCatchCallbacks()); Assert.Equal(row.GetProperty("failure").GetBoolean(), batch.HasFailureCallbacks()); Assert.Equal(row.GetProperty("finally").GetBoolean(), batch.HasFinallyCallbacks()); return;
        }
        if (source == "updated-count-values") { Assert.Equal(row.GetProperty("all").GetBoolean(), new UpdatedBatchJobCounts(row.GetProperty("pending").GetInt64(), row.GetProperty("failed").GetInt64()).AllJobsHaveRanExactlyOnce()); return; }
        if (source == "fake-lifecycle")
        {
            var batch = new BatchFake("lifecycle", "name", 3, 3, 1, ["failed-1"], new Dictionary<string, object?> { ["allowFailures"] = true, ["progress"] = new object?[] { "callback" } }, clock: Clock);
            Assert.Equal(row.GetProperty("freshSame").GetBoolean(), ReferenceEquals(batch, batch.Fresh())); Assert.Same(batch, batch.Add(null).Add("one").Add(new[] { "two", "three" }));
            batch.RecordSuccessfulJob("job"); batch.DecrementPendingJobs("job"); batch.RecordFailedJob("job", new Exception()); var counts = batch.IncrementFailedJobs("job");
            AssertJson(row.GetProperty("before"), Snapshot(batch)); batch.Delete(); batch.Cancel(clock: Clock); AssertJson(row.GetProperty("after"), Snapshot(batch));
            AssertJson(row.GetProperty("added"), batch.Added); Assert.Equal(row.GetProperty("deleted").GetBoolean(), batch.Deleted());
            AssertJson(row.GetProperty("counts"), new { pendingJobs = counts.PendingJobs, failedJobs = counts.FailedJobs }); AssertJson(row.GetProperty("export"), Export(batch.ToArray())); return;
        }
        var command = new Command(); var lookup = new Lookup(); using var services = new ServiceCollection().AddSingleton<IBatchLookup>(lookup).BuildServiceProvider();
        foreach (var step in row.GetProperty("events").EnumerateArray())
        {
            if (step.GetProperty("op").GetString() == "find") { lookup.ExpectedId = step.GetProperty("id").GetString(); lookup.NativeSentinel = step.GetProperty("result").GetString(); lookup.Result = new Batch(lookup.NativeSentinel!, clock: Clock); continue; }
            if (step.GetProperty("op").GetString() == "cancel-fake") { command.FakeBatch!.Cancel(clock: Clock); AssertJson(step.GetProperty("state"), Snapshot(command.FakeBatch)); continue; }
            var args = step.GetProperty("arguments").EnumerateArray().Select(Decode).ToArray();
            object? result = step.GetProperty("method").GetString() switch
            {
                "withBatchId" => command.WithBatchId((string)args[0]!),
                "withFakeBatch" => command.WithFakeBatch((string)args[0]!, (string)args[1]!, (long)args[2]!, (long)args[3]!, (long)args[4]!, ((object?[])args[5]!).Cast<string>(), new Dictionary<string, object?>(), (DateTimeOffset?)args[7], (DateTimeOffset?)args[8], (DateTimeOffset?)args[9], Clock),
                "batch" => command.Batch(services), "batching" => command.Batching(services), _ => throw new InvalidOperationException(),
            };
            AssertJson(step.GetProperty("result"), Result(result, command, lookup));
            AssertJson(step.GetProperty("state"), new { batchId = command.BatchId, fake = command.FakeBatch is { } fake ? Snapshot(fake) : null });
        }
        Assert.Equal(lookup.ExpectedId is null ? 0 : 1, lookup.Calls);
    }
    [Fact]
    public void FakePrecedenceIdentityAndEmptyIdsMatchTheBatchableContract()
    {
        var command = new Command(); Assert.Null(command.Batch()); Assert.False(command.Batching()); command.WithBatchId("0"); Assert.Null(command.Batch());
        command.WithBatchId("real"); Assert.Throws<InvalidOperationException>(() => command.Batch()); var lookup = new Lookup { ExpectedId = "real", Result = new Batch("real", clock: Clock) };
        using var services = new ServiceCollection().AddSingleton<IBatchLookup>(lookup).BuildServiceProvider(); Assert.Same(lookup.Result, command.Batch(services));
        var (self, fake) = command.WithFakeBatch(clock: Clock); Assert.Same(command, self); Assert.True(Guid.TryParse(fake.Id, out _)); Assert.Equal("real", command.BatchId);
        command.WithBatchId("changed"); Assert.Same(fake, command.Batch()); Assert.True(command.Batching()); fake.Delete(); Assert.True(command.Batching()); fake.Cancel(clock: Clock); Assert.False(command.Batching());
    }
    [Fact]
    public void CapturedFakeStateAndOptionMapsRemainIndependent()
    {
        var options = new Dictionary<string, object?> { ["nested"] = new object?[] { "old" } }; var command = new Command(); command.WithFakeBatch(options: options, clock: Clock);
        ((object?[])options["nested"]!)[0] = "new"; Assert.Equal("old", ((object?[])command.FakeBatch!.Options["nested"]!)[0]);
        command.FakeBatch.Add("one"); var capture = new QueueCommandSerializer().Capture(command); command.FakeBatch.Cancel(clock: Clock); command.FakeBatch.Add("two");
        var restored = Assert.IsType<Command>(capture.Restore()); Assert.True(restored.Batching()); Assert.Single(restored.FakeBatch!.Added); Assert.NotSame(command.FakeBatch, restored.FakeBatch);
        restored.FakeBatch.Options["extra"] = true; Assert.False(command.FakeBatch.Options.ContainsKey("extra"));
    }
    private static object? Result(object? value, Command command, Lookup lookup) => value switch
    {
        Command self when ReferenceEquals(self, command) => new { type = "self" },
        BatchFake fake => new { type = "fake-batch", state = Snapshot(fake) },
        ValueTuple<Command, BatchFake> pair => new object?[] { Result(pair.Item1, command, lookup), Result(pair.Item2, command, lookup) },
        Batch batch when ReferenceEquals(batch, lookup.Result) => lookup.NativeSentinel, _ => value,
    };
    private static object Snapshot(Batch batch) => new
    {
        id = batch.Id, name = batch.Name, totalJobs = batch.TotalJobs, pendingJobs = batch.PendingJobs, failedJobs = batch.FailedJobs, failedJobIds = batch.FailedJobIds,
        options = batch.Options.Select(pair => new { key = pair.Key, value = pair.Value }).ToArray(), createdAt = Date(batch.CreatedAt), cancelledAt = Date(batch.CancelledAt), finishedAt = Date(batch.FinishedAt),
    };
    private static string? Date(DateTimeOffset? value) => value?.ToString("yyyy-MM-ddTHH:mm:ss.ffffffzzz", CultureInfo.InvariantCulture);
    private static object? Export(object? value) => value switch
    {
        DateTimeOffset date => new { type = "date", value = Date(date) },
        IReadOnlyDictionary<string, object?> map => map.ToDictionary(pair => pair.Key, pair => Export(pair.Value)), object?[] values => values.Select(Export).ToArray(), _ => value,
    };
    private static object? Decode(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null, JsonValueKind.String => value.GetString(), JsonValueKind.True => true, JsonValueKind.False => false,
        JsonValueKind.Number => value.GetInt64(), JsonValueKind.Array => value.EnumerateArray().Select(Decode).ToArray(),
        JsonValueKind.Object when value.GetProperty("type").GetString() == "date" => DateTimeOffset.Parse(value.GetProperty("value").GetString()!, CultureInfo.InvariantCulture), _ => throw new InvalidOperationException(),
    };
    private static void AssertJson(JsonElement expected, object? actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(actual)), "Expected: " + expected + "\nActual: " + JsonSerializer.Serialize(actual));
    private sealed class Command : IBatchable { public string? BatchId { get; set; } public BatchFake? FakeBatch { get; set; } }
    private sealed class Lookup : IBatchLookup { public string? ExpectedId, NativeSentinel; public Batch? Result; public int Calls; public Batch? Find(string batchId) { Assert.Equal(ExpectedId, batchId); Calls++; return Result; } }
    private sealed class FixedClock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026, 1, 31, 12, 0, 0, TimeSpan.Zero); }
}
