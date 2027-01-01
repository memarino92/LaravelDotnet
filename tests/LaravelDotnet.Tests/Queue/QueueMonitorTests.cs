using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class QueueMonitorTests
{
    public sealed record NativeCase(JsonElement Fixture) { public override string ToString() => Fixture.GetProperty("name").GetString()!; }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-monitoring.json")));
        return document.RootElement.GetProperty("cases").EnumerateArray().Select(row => new object[] { new NativeCase(row.Clone()) }).ToArray();
    }

    [Theory, MemberData(nameof(Cases))]
    public void ReplaysNativeMetricsOutputAndAlerts(NativeCase reference)
    {
        var fixture = reference.Fixture; var planned = fixture.GetProperty("calls").EnumerateArray().ToArray(); var calls = new List<object>(); var events = new List<object>(); var dispatcher = new EventDispatcher();
        var writer = new StringWriter();
        dispatcher.Listen<QueueBusy>(value =>
        {
            Assert.NotEmpty(writer.ToString());
            events.Add(new { connection = value.ConnectionName, queue = value.Queue, size = value.Size });
            if (reference.ToString() == "failed-event") throw new InvalidOperationException("listener failed");
        });
        long? Metric(string connection, string queue, string metric)
        {
            var observed = planned.First(call => call.GetProperty("kind").GetString() == metric && call.GetProperty("connection").GetString() == connection && call.GetProperty("queue").GetString() == queue);
            if (observed.TryGetProperty("error", out var failure))
            {
                calls.Add(new { kind = metric, connection, queue, error = failure.GetString() }); throw new InvalidOperationException(failure.GetString());
            }
            var result = observed.GetProperty("result").ValueKind == JsonValueKind.Null ? null : (long?)observed.GetProperty("result").GetInt64();
            calls.Add(new { kind = metric, connection, queue, result }); return result;
        }
        var monitor = new QueueMonitor(name => { calls.Add(new { kind = "connection", name }); return new Metrics((metric, queue) => Metric(name, queue!, metric)); }, () => "redis", dispatcher, new Clock(fixture.GetProperty("now").GetInt64()));
        var maximum = long.Parse(fixture.GetProperty("max").ToString(), CultureInfo.InvariantCulture); var input = fixture.GetProperty("input"); var selection = input.GetProperty("queues").GetString()!;
        int? code = null; var error = Record.Exception(() => code = monitor.Run(selection, maximum, input.TryGetProperty("--json", out var json) && json.GetBoolean(), writer));
        if (fixture.GetProperty("error").ValueKind == JsonValueKind.Null) Assert.Null(error);
        else Assert.Equal(fixture.GetProperty("error").GetString(), Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Equal(fixture.GetProperty("exitCode").ValueKind == JsonValueKind.Null ? null : (int?)fixture.GetProperty("exitCode").GetInt32(), code);
        AssertJson(fixture.GetProperty("calls"), calls); AssertJson(fixture.GetProperty("events"), events);
        if (input.TryGetProperty("--json", out var asJson) && asJson.GetBoolean() && writer.ToString().Length != 0)
        {
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(fixture.GetProperty("output").GetString()!), JsonNode.Parse(writer.ToString())));
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(fixture.GetProperty("rows").GetRawText()), JsonNode.Parse(writer.ToString())));
        }
        else Assert.Equal(NormalizeText(fixture.GetProperty("output").GetString()!), NormalizeText(writer.ToString()));
    }

    [Fact]
    public void SqliteInspectionReportsRealPendingDelayedAndReservedJobs()
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open(); var clock = new Clock(1767225600);
        using var services = new ServiceCollection().AddSingleton<TimeProvider>(clock).AddLaravelDatabaseQueue(_ => database, _ => new RegisteredQueueCommandCodec()).BuildServiceProvider();
        using var scope = services.CreateScope(); var provider = scope.ServiceProvider; var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository();
        queue.PushRaw("{}", "emails"); queue.PushRaw("{}", "emails"); queue.Pop("emails");
        using (var insert = database.CreateCommand())
        {
            insert.CommandText = "INSERT INTO jobs(queue,payload,attempts,reserved_at,available_at,created_at) VALUES('emails','{}',0,NULL,$future,$now)";
            insert.Parameters.AddWithValue("$future", clock.GetUtcNow().ToUnixTimeSeconds() + 60); insert.Parameters.AddWithValue("$now", clock.GetUtcNow().ToUnixTimeSeconds()); insert.ExecuteNonQuery();
        }
        var monitor = provider.GetRequiredService<QueueMonitor>(); var rows = monitor.Inspect("emails", 3); var row = Assert.Single(rows);
        Assert.Equal((3L, 1L, 1L, 1L, "ALERT"), (row.Size, row.Pending, row.Delayed, row.Reserved, row.Status));
        Assert.Equal(clock.GetUtcNow().ToUnixTimeSeconds(), row.OldestPending);
        QueueBusy? alert = null; provider.GetRequiredService<EventDispatcher>().Listen<QueueBusy>(value => alert = value);
        Assert.Equal(0, monitor.Run("emails", 3, json: true)); Assert.Equal(new QueueBusy("database", "emails", 3), alert);
        Assert.Same(monitor, provider.GetRequiredService<QueueMonitor>());
    }

    [Fact]
    public void CancellationBetweenMetricsStopsFurtherReadsAndOutput()
    {
        using var cancellation = new CancellationTokenSource(); var reads = new List<string>(); var output = new StringWriter();
        var monitor = new QueueMonitor(_ => new Metrics((metric, _) => { reads.Add(metric); cancellation.Cancel(); return 1; }), () => "default", new());
        Assert.Throws<OperationCanceledException>(() => monitor.Run("emails", output: output, cancellationToken: cancellation.Token));
        Assert.Equal(new[] { "size" }, reads); Assert.Empty(output.ToString());
    }

    [Fact]
    public void OutputFailurePreventsAlertDispatchAndUnsupportedTransportFailsExplicitly()
    {
        var alerts = 0; var events = new EventDispatcher(); events.Listen<QueueBusy>(_ => alerts++);
        var monitor = new QueueMonitor(_ => new Metrics((_, _) => 1), () => "default", events);
        Assert.Throws<IOException>(() => monitor.Run("emails", 1, json: true, output: new BrokenWriter())); Assert.Equal(0, alerts);
        var unsupported = new QueueMonitor(_ => new Unsupported(), () => "default", events);
        Assert.Throws<NotSupportedException>(() => unsupported.Inspect("emails"));
    }

    private static void AssertJson(JsonElement expected, object actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(actual)));
    private static string NormalizeText(string text) => string.Join('\n', text.Split('\n').Select(line => Regex.Replace(line, @"\s*\.{2,}\s*", "  ").Trim()).Where(line => line.Length != 0));
    private sealed class Clock(long timestamp) : TimeProvider { public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeSeconds(timestamp); }
    private sealed class BrokenWriter : StringWriter { public override void WriteLine(string? value) => throw new IOException("output failed"); }
    private class Unsupported : IQueue
    {
        public object? Push(object command, string? queue = null) => throw new NotSupportedException();
        public object? Later(object delay, object command, string? queue = null) => throw new NotSupportedException();
        public void Bulk(IReadOnlyList<object> commands, string? queue = null) => throw new NotSupportedException();
    }
    private sealed class Metrics(Func<string, string?, long?> read) : Unsupported, IQueueMonitoringMetrics
    {
        public long Size(string? queue = null) => read("size", queue)!.Value;
        public long? PendingSize(string? queue = null) => read("pendingSize", queue);
        public long? DelayedSize(string? queue = null) => read("delayedSize", queue);
        public long? ReservedSize(string? queue = null) => read("reservedSize", queue);
        public long? CreationTimeOfOldestPendingJob(string? queue = null) => read("creationTimeOfOldestPendingJob", queue);
    }
}
