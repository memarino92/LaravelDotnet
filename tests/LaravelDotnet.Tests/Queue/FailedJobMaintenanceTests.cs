using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LaravelDotnet.Queue.Failed;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class FailedJobMaintenanceTests
{
    public sealed record NativeCase(JsonElement Fixture) { public override string ToString() => Fixture.TryGetProperty("source", out var source) ? source.GetString()! : Fixture.GetProperty("name").GetString()!; }
    public static IEnumerable<object[]> Cases()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "failed-job-maintenance.json")));
        return new[] { "cases", "policies" }.SelectMany(property => json.RootElement.GetProperty(property).EnumerateArray().Select(row => new object[] { new NativeCase(row.Clone()) })).ToArray();
    }
    [Theory, MemberData(nameof(Cases))]
    public void NativeCommandCasesReplay(NativeCase reference)
    {
        var fixture = reference.Fixture; var run = fixture.GetProperty("runs")[0]; var calls = new List<object?[]>();
        var planned = fixture.GetProperty("calls").EnumerateArray().ToArray(); var forgetIndex = 0;
        var provider = new Provider(calls)
        {
            ForgetResult = id =>
            {
                Assert.Equal(planned[forgetIndex++].GetProperty("arguments")[0].GetString(), id);
                if (run.GetProperty("error").ValueKind != JsonValueKind.Null) throw new InvalidOperationException("forget failed");
                var name = reference.ToString();
                return name switch
                {
                    "testItFailsWhenAJobCannotBeFound" => false,
                    "testItForgetsTheRemainingJobsWhenOneCannotBeFound" => !Equals(id, "6"),
                    "forget-duplicates" => forgetIndex != 2,
                    _ => true
                };
            }
        };
        IFailedJobProvider selected = reference.ToString() == "prune-unsupported" ? new NullFailedJobProvider() : provider;
        var maintenance = new FailedJobMaintenance(selected, new Clock()); var writer = new StringWriter(); int? result = null;
        var hours = run.GetProperty("hours").ValueKind == JsonValueKind.Null ? (double?)null : double.Parse(run.GetProperty("hours").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
        var error = Record.Exception(() => result = run.GetProperty("command").GetString() switch
        {
            "queue:forget" => maintenance.Forget(run.GetProperty("ids").EnumerateArray().Select(value => (object?)value.GetString()), writer),
            "queue:flush" => maintenance.Flush(new FailedJobFlushOptions { Hours = hours, Queue = run.GetProperty("queue").GetString(), Prohibited = run.GetProperty("prohibited").GetBoolean() }, writer),
            "queue:prune-failed" => maintenance.Prune(hours ?? 24, writer),
            _ => throw new InvalidOperationException()
        });
        if (run.GetProperty("error").ValueKind == JsonValueKind.Null) Assert.Null(error);
        else Assert.Equal(run.GetProperty("error").GetString(), Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Equal(run.GetProperty("exitCode").ValueKind == JsonValueKind.Null ? null : run.GetProperty("exitCode").GetInt32(), result);
        Assert.Equal(Output(run.GetProperty("output").GetString()!), Output(writer.ToString()));
        var expected = planned.Select(call =>
        {
            var kind = call.GetProperty("kind").GetString(); var arguments = call.GetProperty("arguments");
            return kind switch
            {
                "forget" => new object?[] { kind, arguments[0].GetString() },
                "flush" => [kind, arguments[0].ValueKind == JsonValueKind.Null ? null : double.Parse(arguments[0].GetString()!, System.Globalization.CultureInfo.InvariantCulture), arguments[1].GetString()],
                "prune" => [kind, arguments[0].GetInt64()],
                _ => throw new InvalidOperationException(kind)
            };
        }).ToArray();
        Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(expected), JsonSerializer.SerializeToNode(calls)));
    }

    [Fact]
    public void SqliteMaintenanceHonorsRetentionQueueFiltersAndMissingIds()
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open(); var clock = new Clock();
        var provider = new DatabaseFailedJobProvider(database, clock: clock); provider.CreateRepository();
        var oldMail = provider.Log("db", "mail", "{}", new Exception()); var oldOther = provider.Log("db", "other", "{}", new Exception());
        clock.Now = clock.Now.AddHours(30); var freshMail = provider.Log("db", "mail", "{}", new Exception());
        using var root = new ServiceCollection().AddSingleton<TimeProvider>(clock).AddLaravelFailedJobs(_ => provider).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var maintenance = scope.ServiceProvider.GetRequiredService<FailedJobMaintenance>();
        Assert.Equal(0, maintenance.Flush(new FailedJobFlushOptions { Hours = 24, Queue = "mail" }));
        Assert.Null(provider.Find(oldMail)); Assert.NotNull(provider.Find(oldOther)); Assert.NotNull(provider.Find(freshMail));
        var output = new StringWriter(); Assert.Equal(1, maintenance.Forget(new object?[] { "missing", freshMail }, output));
        Assert.Null(provider.Find(freshMail)); Assert.Contains("No failed job matches", output.ToString());
        Assert.Equal(0, maintenance.Prune(24, output)); Assert.Empty(provider.All()); Assert.Contains("1 entries deleted.", output.ToString());
    }

    [Fact]
    public void ProhibitedFlushDoesNotChangeStorageAndZeroHoursStillAppliesTheQueueFilter()
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open(); var provider = new DatabaseFailedJobProvider(database); provider.CreateRepository();
        var zeroQueue = provider.Log("db", "0", "{}", new Exception()); var other = provider.Log("db", "other", "{}", new Exception());
        var maintenance = new FailedJobMaintenance(provider); var output = new StringWriter();
        Assert.Equal(0, maintenance.Flush(new FailedJobFlushOptions { Prohibited = true }, output)); Assert.Equal(2, provider.Count());
        Assert.Contains("prohibited", output.ToString());
        Assert.Equal(0, maintenance.Flush(new FailedJobFlushOptions { Hours = 0, Queue = "0" }));
        Assert.Null(provider.Find(zeroQueue)); Assert.NotNull(provider.Find(other));
    }

    [Fact]
    public void CancellationAfterAForgetStopsBeforeResolvingAnotherIdAndDisposesTheIterator()
    {
        using var cancellation = new CancellationTokenSource(); var yielded = 0; var disposed = false; var calls = new List<object?[]>();
        IEnumerable<object?> Ids() { try { foreach (var id in new[] { "one", "two" }) { yielded++; yield return id; } } finally { disposed = true; } }
        var provider = new Provider(calls) { ForgetResult = _ => { cancellation.Cancel(); return true; } };
        Assert.Throws<OperationCanceledException>(() => new FailedJobMaintenance(provider).Forget(Ids(), cancellationToken: cancellation.Token));
        Assert.Equal(1, yielded); Assert.True(disposed); Assert.Single(calls);
    }

    [Fact]
    public void PreCancelledMaintenanceDoesNotTouchTheProvider()
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel(); var calls = new List<object?[]>(); var maintenance = new FailedJobMaintenance(new Provider(calls));
        Assert.Throws<OperationCanceledException>(() => maintenance.Forget(new object?[] { "one" }, cancellationToken: cancellation.Token));
        Assert.Throws<OperationCanceledException>(() => maintenance.Flush(new FailedJobFlushOptions(), cancellationToken: cancellation.Token));
        Assert.Throws<OperationCanceledException>(() => maintenance.Prune(cancellationToken: cancellation.Token)); Assert.Empty(calls);
    }

    private static string[] Output(string output) => output.Replace("\r", "", StringComparison.Ordinal).Split('\n')
        .Select(line => Regex.Replace(line.Trim(), "^(INFO|ERROR|WARN)\\s+", "")).Where(line => line.Length > 0).ToArray();
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = DateTimeOffset.Parse("2026-01-01T00:00:00+00:00", global::System.Globalization.CultureInfo.InvariantCulture); public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Provider(List<object?[]> calls) : IFailedJobProvider, IPrunableFailedJobProvider
    {
        public Func<object?, bool> ForgetResult { get; init; } = _ => true;
        public bool Forget(object? id) { calls.Add(["forget", id]); return ForgetResult(id); }
        public void Flush(double? hours = null, string? queue = null) => calls.Add(["flush", hours, queue]);
        public long Prune(DateTimeOffset before) { calls.Add(["prune", before.ToUnixTimeSeconds()]); return 3; }
        public object? Log(string connection, string queue, string payload, Exception error) => throw new NotSupportedException();
        public IReadOnlyList<object?> Ids(string? queue = null) => throw new NotSupportedException();
        public IReadOnlyList<FailedJob> All() => throw new NotSupportedException();
        public FailedJob? Find(object? id) => throw new NotSupportedException();
        public long Count(string? connection = null, string? queue = null) => throw new NotSupportedException();
    }
}
