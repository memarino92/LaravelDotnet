using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LaravelDotnet.Bus;
using LaravelDotnet.Cache;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Failed;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class BatchFailedJobRetryTests
{
    public sealed record NativeCase(JsonElement Fixture) { public override string ToString() => Fixture.TryGetProperty("source", out var source) ? source.GetString()! : Fixture.GetProperty("name").GetString()!; }
    public static IEnumerable<object[]> Cases()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "batch-retries.json")));
        return new[] { "cases", "policies" }.SelectMany(property => json.RootElement.GetProperty(property).EnumerateArray().Select(row => new object[] { new NativeCase(row.Clone()) })).ToArray();
    }
    [Theory, MemberData(nameof(Cases))]
    public void NativeCommandAndIsolationCasesReplay(NativeCase reference)
    {
        var fixture = reference.Fixture; var run = fixture.GetProperty("runs")[0]; var calls = new List<object?[]>();
        var lookup = new Lookup();
        foreach (var call in fixture.GetProperty("calls").EnumerateArray())
        {
            if (call[0].GetString() != "find") continue;
            lookup.Batches[call[1].GetString()!] = call[2].ValueKind == JsonValueKind.Null ? null : new Batch(call[1].GetString()!, failedJobIds: call[2].EnumerateArray().Select(id => id.GetString()!));
        }
        lookup.Observe = (id, batch) => calls.Add(["find", id, batch?.FailedJobIds]);
        var expectedCalls = fixture.GetProperty("calls").EnumerateArray().ToArray();
        var mutex = new Mutex(calls) { Available = expectedCalls.Any(call => call[0].GetString() == "forget") };
        var writer = new StringWriter(); int? result = null;
        var retry = new BatchFailedJobRetrier(lookup, (id, _) =>
        {
            calls.Add(["child", "queue:retry", new { id }]);
            if (run.GetProperty("error").ValueKind != JsonValueKind.Null) throw new InvalidOperationException("child retry failed");
            return reference.ToString() == "child-failure" && id == "job-1" ? 1 : 0;
        }, mutex);
        var isolation = run.GetProperty("isolated");
        var error = Record.Exception(() => result = retry.Retry(new BatchFailedJobRetryOptions
        {
            Ids = run.GetProperty("ids").EnumerateArray().Select(value => value.GetString()).ToArray(), Isolated = isolation.ValueKind != JsonValueKind.False,
            IsolationExitCode = isolation.ValueKind == JsonValueKind.String ? int.Parse(isolation.GetString()!, System.Globalization.CultureInfo.InvariantCulture) : 0
        }, writer));
        if (run.GetProperty("error").ValueKind == JsonValueKind.Null) Assert.Null(error);
        else Assert.Equal(run.GetProperty("error").GetString(), Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Equal(run.GetProperty("exitCode").ValueKind == JsonValueKind.Null ? null : run.GetProperty("exitCode").GetInt32(), result);
        Assert.Equal(Output(run.GetProperty("output").GetString()!), Output(writer.ToString()));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(fixture.GetProperty("calls").GetRawText()), JsonSerializer.SerializeToNode(calls)));
    }

    [Fact]
    public void DefaultMutexIsSharedAcrossScopesAndReleasesAfterExceptionsOrCancellation()
    {
        using var root = new ServiceCollection().AddLaravelFailedJobs(_ => new NullFailedJobProvider()).BuildServiceProvider(validateScopes: true);
        using var firstScope = root.CreateScope(); using var secondScope = root.CreateScope();
        var first = firstScope.ServiceProvider.GetRequiredService<IBatchRetryMutex>(); var second = secondScope.ServiceProvider.GetRequiredService<IBatchRetryMutex>(); Assert.Same(first, second);
        using var owner = first.TryAcquire("batch"); Assert.NotNull(owner); Assert.Null(second.TryAcquire("batch"));
        owner.Dispose(); using var next = second.TryAcquire("batch"); Assert.NotNull(next); next.Dispose();
        var lookup = new Lookup(); lookup.Batches["batch"] = new Batch("batch", failedJobIds: ["one", "two"]);
        var failure = new InvalidOperationException("retry failed");
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => new BatchFailedJobRetrier(lookup, (_, _) => throw failure, first).Retry(new BatchFailedJobRetryOptions { Ids = ["batch"], Isolated = true })));
        using var afterFailure = second.TryAcquire("batch"); Assert.NotNull(afterFailure); afterFailure.Dispose();
        using var cancellation = new CancellationTokenSource(); var ran = 0;
        Assert.Throws<OperationCanceledException>(() => new BatchFailedJobRetrier(lookup, (_, _) => { ran++; cancellation.Cancel(); return 0; }, first)
            .Retry(new BatchFailedJobRetryOptions { Ids = ["batch"], Isolated = true }, cancellationToken: cancellation.Token));
        Assert.Equal(1, ran); using var afterCancellation = second.TryAcquire("batch"); Assert.NotNull(afterCancellation);
    }

    [Fact]
    public void ExpiredOwnersCannotReleaseAReplacementLease()
    {
        var clock = new Clock(); var store = new ArrayCacheStore(clock); var mutex = new ArrayBatchRetryMutex(store);
        using var stale = mutex.TryAcquire("batch"); Assert.NotNull(stale); clock.Now = clock.Now.AddHours(1);
        using var replacement = mutex.TryAcquire("batch"); Assert.NotNull(replacement); stale.Dispose(); Assert.Null(mutex.TryAcquire("batch"));
        replacement.Dispose(); using var after = mutex.TryAcquire("batch"); Assert.NotNull(after);
    }

    [Fact]
    public void RegisteredMutexSelectsTheCurrentDefaultStoreAndReleasesItsOriginalStore()
    {
        using var root = new ServiceCollection().AddLaravelFailedJobs(_ => new NullFailedJobProvider()).BuildServiceProvider(validateScopes: true);
        var registry = root.GetRequiredService<CacheStoreRegistry>(); var mutex = root.GetRequiredService<IBatchRetryMutex>();
        using var original = mutex.TryAcquire("batch"); Assert.NotNull(original);
        registry.Register("other", new CacheRepository(new ArrayCacheStore())); registry.DefaultStore = "other";
        using var other = mutex.TryAcquire("batch"); Assert.NotNull(other); registry.DefaultStore = "array";
        Assert.Null(mutex.TryAcquire("batch")); other.Dispose(); registry.DefaultStore = "other";
        using var afterOther = mutex.TryAcquire("batch"); Assert.NotNull(afterOther); registry.DefaultStore = "array";
        original.Dispose(); using var afterOriginal = mutex.TryAcquire("batch"); Assert.NotNull(afterOriginal);
    }

    [Fact]
    public void MissingFailureRecordsRetainTheChildCommandsSuccessfulExitConvention()
    {
        var lookup = new Lookup(); lookup.Batches["batch"] = new Batch("batch", failedJobIds: ["missing-job"]);
        using var root = new ServiceCollection().AddSingleton<IBatchLookup>(lookup).AddLaravelQueues().AddLaravelFailedJobs(_ => new NullFailedJobProvider()).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var output = new StringWriter();
        Assert.Equal(0, scope.ServiceProvider.GetRequiredService<BatchFailedJobRetrier>().Retry(new BatchFailedJobRetryOptions { Ids = ["batch"] }, output));
        Assert.Contains("missing-job ... DONE", output.ToString()); Assert.DoesNotContain("Unable to find failed job", output.ToString());
        Assert.Equal(new[] { "missing-job" }, lookup.Batches["batch"]!.FailedJobIds);
    }

    [Fact]
    public async Task RegisteredBatchRetriesRequeueStoredFailuresAndUpdateTheBatchOnDelivery()
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open(); var trace = new List<string>();
        using var root = new ServiceCollection().AddSingleton(trace).AddLaravelBatches()
            .AddScoped<IBatchRepository>(services => new SqliteBatchRepository(database, services: services))
            .AddLaravelDatabaseQueue(_ => database, _ => new RegisteredQueueCommandCodec().RegisterJson<Command>("batch-retry-v1"))
            .AddLaravelFailedJobs(_ => new DatabaseUuidFailedJobProvider(database)).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        var batches = (SqliteBatchRepository)services.GetRequiredService<IBatchRepository>(); batches.CreateRepository();
        var failures = (DatabaseUuidFailedJobProvider)services.GetRequiredService<IFailedJobProvider>(); failures.CreateRepository();
        var queue = (DatabaseQueue)services.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository();
        var batch = services.GetRequiredService<BusDispatcher>().Batch([new Command()]).Dispatch();
        var original = queue.Pop()!; var uuid = original.Uuid!; var payload = original.RawBody; original.Delete();
        batches.IncrementFailedJobs(batch.Id, uuid); failures.Log("database", "default", payload, new Exception("original failure"));
        Assert.Contains(uuid, batches.Find(batch.Id)!.FailedJobIds);
        var writer = new StringWriter();
        Assert.Equal(0, services.GetRequiredService<BatchFailedJobRetrier>().Retry(new BatchFailedJobRetryOptions { Ids = [batch.Id], Isolated = true }, writer));
        Assert.Null(failures.Find(uuid)); Assert.Contains(uuid, batches.Find(batch.Id)!.FailedJobIds); Assert.Contains("DONE", writer.ToString());
        await services.GetRequiredService<Worker>().ProcessAsync("database", queue.Pop()!);
        Assert.Equal(new[] { "delivered" }, trace); Assert.Empty(batches.Find(batch.Id)!.FailedJobIds);
    }

    private static string[] Output(string output) => output.Replace("\r", "", StringComparison.Ordinal).Split('\n')
        .Select(line => Regex.Replace(line.Trim().Replace("<duration> ", "", StringComparison.Ordinal), "^(INFO|ERROR)\\s+", "")).Where(line => line.Length > 0).ToArray();
    private sealed class Lookup : IBatchLookup
    {
        public Dictionary<string, Batch?> Batches { get; } = []; public Action<string, Batch?>? Observe;
        public Batch? Find(string id) { var batch = Batches.GetValueOrDefault(id); Observe?.Invoke(id, batch); return batch; }
    }
    private sealed class Mutex(List<object?[]> calls) : IBatchRetryMutex
    {
        public bool Available;
        public IDisposable? TryAcquire(string identity) { calls.Add(["create", identity]); return Available ? new Lease(() => calls.Add(["forget", identity])) : null; }
    }
    private sealed class Lease(Action release) : IDisposable { public void Dispose() => release(); }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = DateTimeOffset.UnixEpoch; public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Command : Queueable, IShouldQueue, IBatchable, IInteractsWithQueue
    {
        public string? BatchId { get; set; } public BatchFake? FakeBatch { get; set; }
        [System.Text.Json.Serialization.JsonIgnore] public QueueJob? Job { get; set; }
        public void Handle(List<string> trace) => trace.Add("delivered");
    }
}
