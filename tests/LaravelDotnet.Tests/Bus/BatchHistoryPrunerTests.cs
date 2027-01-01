using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LaravelDotnet.Bus;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Bus;

public class BatchHistoryPrunerTests
{
    public sealed record NativeCase(JsonElement Fixture) { public override string ToString() => Fixture.TryGetProperty("source", out var source) ? source.GetString()! : Fixture.GetProperty("name").GetString()!; }
    public static IEnumerable<object[]> Cases()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "batch-pruning.json")));
        return new[] { "cases", "policies" }.SelectMany(property => json.RootElement.GetProperty(property).EnumerateArray().Select(row => new object[] { new NativeCase(row.Clone()) })).ToArray();
    }
    [Theory, MemberData(nameof(Cases))]
    public void NativeCommandRetentionCasesReplay(NativeCase reference)
    {
        var fixture = reference.Fixture; var run = fixture.GetProperty("runs")[0]; var calls = new List<object?>(); var clock = new Clock();
        var original = fixture.TryGetProperty("source", out _);
        long Observe(string method, DateTimeOffset before)
        {
            calls.Add(new { kind = method, arguments = new[] { before.ToUnixTimeSeconds() } });
            if (reference.ToString() == "error") throw new InvalidOperationException("prune failed");
            if (reference.ToString() == "clock-advances" && method != "pruneCancelled") clock.Now = clock.Now.AddHours(1);
            return original ? 0 : method switch { "prune" => 5, "pruneUnfinished" => 3, _ => 2 };
        }
        var capability = fixture.TryGetProperty("capability", out var configured) ? configured.GetString() : "database";
        IBatchRepository repository = capability switch { "none" => new Repository(), "finished" => new FinishedRepository(Observe), _ => new FullRepository(Observe) };
        var writer = new StringWriter(); int? result = null;
        var error = Record.Exception(() => result = new BatchHistoryPruner(repository, clock).Prune(new BatchPruningOptions
        { Hours = Number(run.GetProperty("hours"))!.Value, UnfinishedHours = Number(run.GetProperty("unfinished")), CancelledHours = Number(run.GetProperty("cancelled")) }, writer));
        if (run.GetProperty("error").ValueKind == JsonValueKind.Null) Assert.Null(error);
        else Assert.Equal(run.GetProperty("error").GetString(), Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Equal(run.GetProperty("exitCode").ValueKind == JsonValueKind.Null ? null : run.GetProperty("exitCode").GetInt32(), result);
        if (run.GetProperty("output").ValueKind != JsonValueKind.Null) Assert.Equal(Output(run.GetProperty("output").GetString()!), Output(writer.ToString()));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(fixture.GetProperty("calls").GetRawText()), JsonSerializer.SerializeToNode(calls)));
    }

    [Fact]
    public void SqliteRetentionDeletesOnlyTheCorrespondingOldHistoryAndPreservesBoundaryRows()
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open(); var clock = new Clock();
        using var root = new ServiceCollection().AddSingleton<TimeProvider>(clock).AddLaravelBatches()
            .AddScoped<IBatchRepository>(provider => new SqliteBatchRepository(database, clock: clock, services: provider)).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var repository = (SqliteBatchRepository)scope.ServiceProvider.GetRequiredService<IBatchRepository>(); repository.CreateRepository();
        var finished = repository.Store("finished"); repository.MarkAsFinished(finished.Id);
        var unfinished = repository.Store("unfinished"); var cancelled = repository.Store("cancelled");
        clock.Now = clock.Now.AddHours(24); var boundary = repository.Store("boundary");
        clock.Now = clock.Now.AddHours(24); var fresh = repository.Store("fresh"); repository.Cancel(cancelled.Id);
        var output = new StringWriter(); var pruner = scope.ServiceProvider.GetRequiredService<BatchHistoryPruner>();
        Assert.Equal(0, pruner.Prune(new BatchPruningOptions { Hours = 24 }, output));
        Assert.Null(repository.Find(finished.Id)); Assert.NotNull(repository.Find(unfinished.Id)); Assert.NotNull(repository.Find(cancelled.Id));
        Assert.Equal(0, pruner.Prune(new BatchPruningOptions { Hours = 24, CancelledHours = 24 }, output));
        Assert.Null(repository.Find(cancelled.Id)); Assert.NotNull(repository.Find(unfinished.Id));
        Assert.Equal(0, pruner.Prune(new BatchPruningOptions { Hours = 24, UnfinishedHours = 24 }, output));
        Assert.Null(repository.Find(unfinished.Id)); Assert.NotNull(repository.Find(boundary.Id)); Assert.NotNull(repository.Find(fresh.Id));
        clock.Now = clock.Now.AddSeconds(1);
        Assert.Equal(0, pruner.Prune(new BatchPruningOptions { Hours = 24, UnfinishedHours = 0 }, output));
        Assert.Empty(repository.Get()); Assert.Contains("2 unfinished entries deleted.", output.ToString());
    }

    [Fact]
    public void CancellationBetweenRetentionPhasesStopsBeforeAnotherStorageCall()
    {
        using var cancellation = new CancellationTokenSource(); var calls = new List<string>();
        var repository = new FullRepository((method, _) => { calls.Add(method); cancellation.Cancel(); return 4; }); var output = new StringWriter();
        Assert.Throws<OperationCanceledException>(() => new BatchHistoryPruner(repository).Prune(new BatchPruningOptions { UnfinishedHours = 0, CancelledHours = 0 }, output, cancellation.Token));
        Assert.Equal(new[] { "prune" }, calls); Assert.Equal(new[] { "4 entries deleted." }, Output(output.ToString()));
    }

    [Fact]
    public void PreCancelledPruningDoesNotInvokeARepository()
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var repository = new FullRepository((_, _) => throw new InvalidOperationException("Storage must not be called."));
        Assert.Throws<OperationCanceledException>(() => new BatchHistoryPruner(repository).Prune(new BatchPruningOptions(), cancellationToken: cancellation.Token));
    }

    [Fact]
    public void ExistingExplicitFullPruningImplementationsRemainSupported()
    {
        var calls = new List<string>();
        Assert.Equal(0, new BatchHistoryPruner(new ExplicitRepository(calls.Add)).Prune(new BatchPruningOptions { UnfinishedHours = 0, CancelledHours = 0 }));
        Assert.Equal(new[] { "finished", "unfinished", "cancelled" }, calls);
    }

    private static double? Number(JsonElement value) => value.ValueKind switch { JsonValueKind.Null => null, JsonValueKind.String => double.Parse(value.GetString()!, System.Globalization.CultureInfo.InvariantCulture), _ => value.GetDouble() };
    private static string[] Output(string output) => output.Replace("\r", "", StringComparison.Ordinal).Split('\n').Select(line => Regex.Replace(line.Trim(), "^INFO\\s+", "")).Where(line => line.Length > 0).ToArray();
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = DateTimeOffset.Parse("2026-01-01T00:00:00+00:00", global::System.Globalization.CultureInfo.InvariantCulture); public override DateTimeOffset GetUtcNow() => Now; }
    private class Repository : IBatchRepository
    {
        public Batch? Find(string id) => throw new NotSupportedException();
        public IReadOnlyList<Batch> Get(int limit = 50, string? before = null) => throw new NotSupportedException();
        public Batch Store(string name = "", IReadOnlyDictionary<string, object?>? options = null) => throw new NotSupportedException();
        public void IncrementTotalJobs(string id, long amount) => throw new NotSupportedException();
        public UpdatedBatchJobCounts DecrementPendingJobs(string id, string jobId) => throw new NotSupportedException();
        public UpdatedBatchJobCounts IncrementFailedJobs(string id, string jobId) => throw new NotSupportedException();
        public void MarkAsFinished(string id) => throw new NotSupportedException();
        public void Cancel(string id) => throw new NotSupportedException();
        public void Delete(string id) => throw new NotSupportedException();
        public T Transaction<T>(Func<T> callback) => throw new NotSupportedException();
        public void RollBack() => throw new NotSupportedException();
    }
    private class FinishedRepository(Func<string, DateTimeOffset, long> observe) : Repository, IPrunableBatchHistory
    {
        protected Func<string, DateTimeOffset, long> Observe { get; } = observe;
        public long Prune(DateTimeOffset before) => Observe("prune", before);
    }
    private sealed class FullRepository(Func<string, DateTimeOffset, long> observe) : FinishedRepository(observe), IPrunableBatchRepository
    {
        public long PruneUnfinished(DateTimeOffset before) => Observe("pruneUnfinished", before);
        public long PruneCancelled(DateTimeOffset before) => Observe("pruneCancelled", before);
    }
    private sealed class ExplicitRepository(Action<string> observe) : Repository, IPrunableBatchRepository
    {
        long IPrunableBatchRepository.Prune(DateTimeOffset before) { observe("finished"); return 0; }
        long IPrunableBatchRepository.PruneUnfinished(DateTimeOffset before) { observe("unfinished"); return 0; }
        long IPrunableBatchRepository.PruneCancelled(DateTimeOffset before) { observe("cancelled"); return 0; }
    }
}
