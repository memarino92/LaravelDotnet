using System.Text.Json;
using LaravelDotnet.Cache;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class QueueWorkerRestarterTests
{
    public sealed record NativeCase(JsonElement Fixture) { public override string ToString() => Fixture.TryGetProperty("source", out var source) ? source.GetString()! : Fixture.GetProperty("name").GetString()!; }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-restarts.json")));
        return new[] { "cases", "policies" }.SelectMany(key => document.RootElement.GetProperty(key).EnumerateArray().Select(row => new object[] { new NativeCase(row.Clone()) })).ToArray();
    }

    [Theory, MemberData(nameof(Cases))]
    public void ReplaysNativeRestartCommand(NativeCase reference)
    {
        var fixture = reference.Fixture; var name = reference.ToString(); var clock = new Clock();
        using var services = new ServiceCollection().AddLaravelQueues().BuildServiceProvider(); using var scope = services.CreateScope();
        var worker = scope.ServiceProvider.GetRequiredService<Worker>(); var writes = new List<(string, long)>(); long? stored = name == "disabled-existing" ? 123 : null;
        var restarter = new QueueWorkerRestarter(worker, (key, timestamp) =>
        {
            writes.Add((key, timestamp));
            if (name == "write-failure") throw new InvalidOperationException("cache unavailable");
            if (name == "false-write") return false;
            stored = timestamp; return true;
        }, clock);
        foreach (var run in fixture.GetProperty("runs").EnumerateArray())
        {
            clock.Now = DateTimeOffset.FromUnixTimeSeconds(run.GetProperty("timestamp").GetInt64()); worker.Restartable = run.GetProperty("enabled").GetBoolean();
            var output = new StringWriter(); int? code = null; var error = Record.Exception(() => code = restarter.Restart(output));
            if (run.GetProperty("error").ValueKind == JsonValueKind.Null) Assert.Null(error);
            else Assert.Equal(run.GetProperty("error").GetString(), Assert.IsType<InvalidOperationException>(error).Message);
            Assert.Equal(run.GetProperty("exitCode").ValueKind == JsonValueKind.Null ? null : (int?)run.GetProperty("exitCode").GetInt32(), code);
            var native = run.GetProperty("output").GetString()!.Trim(); var prefix = native.IndexOf("  ", StringComparison.Ordinal);
            Assert.Equal(prefix < 0 ? native : native[(prefix + 2)..].Trim(), output.ToString().Trim());
        }
        Assert.Equal(fixture.GetProperty("writes").EnumerateArray().Select(row => (row[0].GetString()!, row[1].GetInt64())), writes);
        Assert.Equal(fixture.GetProperty("stored").ValueKind == JsonValueKind.Null ? null : (long?)fixture.GetProperty("stored").GetInt64(), stored);
    }

    [Theory]
    [InlineData(true, WorkerStopReason.ReceivedRestartSignal, 1, false)]
    [InlineData(false, WorkerStopReason.QueueEmpty, 2, false)]
    [InlineData(true, WorkerStopReason.QueueEmpty, 2, true)]
    public async Task RestartAfterDeliveryStopsDaemonBeforeNextClaim(bool restartable, WorkerStopReason expected, long handled, bool existingSignal)
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open(); var clock = new Clock();
        using var services = new ServiceCollection().AddSingleton<TimeProvider>(clock).AddScoped<WorkerDaemonTests.Recorder>()
            .AddLaravelDatabaseQueue(_ => database, _ => new RegisteredQueueCommandCodec().RegisterJson<WorkerDaemonTests.Command>("command")).BuildServiceProvider();
        using var scope = services.CreateScope(); var provider = scope.ServiceProvider;
        var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository();
        queue.BulkCommands([new WorkerDaemonTests.Command(), new WorkerDaemonTests.Command()]);
        var worker = provider.GetRequiredService<Worker>(); worker.Restartable = restartable;
        var restarter = provider.GetRequiredService<QueueWorkerRestarter>();
        if (existingSignal) Assert.Equal(0, restarter.Restart());
        provider.GetRequiredService<WorkerDaemonTests.Recorder>().OnHandled = () => Assert.Equal(restartable ? 0 : 1, restarter.Restart());
        Assert.Equal(0, await worker.DaemonAsync("database", "default", new() { StopWhenEmpty = true, Sleep = 0, Memory = 0 }));
        Assert.Equal(expected, worker.LastStopReason); Assert.Equal(handled, worker.JobsProcessed); Assert.Equal(2 - handled, queue.Size());
        Assert.Same(restarter, provider.GetRequiredService<QueueWorkerRestarter>());
    }

    [Fact]
    public void SignalDoesNotExpireAndCancelledBroadcastDoesNotWrite()
    {
        var clock = new Clock(); using var services = new ServiceCollection().AddSingleton<TimeProvider>(clock).AddLaravelQueues().BuildServiceProvider();
        using var scope = services.CreateScope(); var restarter = scope.ServiceProvider.GetRequiredService<QueueWorkerRestarter>(); var cache = scope.ServiceProvider.GetRequiredService<CacheRepository>();
        Assert.Equal(0, restarter.Restart()); var timestamp = clock.Now.ToUnixTimeSeconds(); clock.Now = clock.Now.AddYears(1);
        Assert.Equal(timestamp, cache.Get(QueueWorkerRestarter.CacheKey));
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => restarter.Restart(cancellationToken: cancellation.Token));
        Assert.Equal(timestamp, cache.Get(QueueWorkerRestarter.CacheKey));
    }

    private sealed class Clock : TimeProvider { public DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1767225600); public override DateTimeOffset GetUtcNow() => Now; }
}
