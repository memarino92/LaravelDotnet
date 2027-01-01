using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class DatabaseQueueInspectionTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "database-queue-inspection.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
            if (row.GetProperty("source").GetString() is { } source && (source.StartsWith("testTotal", StringComparison.Ordinal) || source.StartsWith("testAll", StringComparison.Ordinal) || source is "testPendingJobs" or "testDelayedJobs" or "testReservedJobs")) yield return [source, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalSqliteAssertionsReplay(string source, string expected)
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var clock = new Clock();
        var queue = new DatabaseQueue(db, clock: clock); queue.CreateRepository();
        foreach (var name in new[] { "default", "emails" })
        foreach (var state in new[] { "pending", "delayed", "reserved" })
            queue.GetTable().Insert(db, new Dictionary<string, object?> {
                ["queue"] = name, ["payload"] = JsonSerializer.Serialize(new { uuid = name + "-" + state + "-uuid", displayName = name + "-" + state, job = "foo", data = Array.Empty<object>(), createdAt = 1000000 }),
                ["attempts"] = state == "reserved" ? name == "default" ? 1 : 2 : 0,
                ["reserved_at"] = state == "reserved" ? clock.GetUtcNow().ToUnixTimeSeconds() : null,
                ["available_at"] = clock.GetUtcNow().ToUnixTimeSeconds() + (state == "delayed" ? 1 : state == "reserved" ? -10 : 0), ["created_at"] = 1000000 });
        var assertions = new List<object?[]>(); void Same(object? value) => assertions.Add(["same", value]);
        if (source.StartsWith("testTotal", StringComparison.Ordinal))
            Same(source switch { "testTotalSize" => queue.TotalSize(), "testTotalPendingSize" => queue.TotalPendingSize(), "testTotalDelayedSize" => queue.TotalDelayedSize(), _ => queue.TotalReservedSize() });
        else
        {
            var reserved = source.Contains("Reserved", StringComparison.Ordinal); var delayed = source.Contains("Delayed", StringComparison.Ordinal);
            IReadOnlyList<InspectedJob> Jobs(string? name) => reserved ? queue.ReservedJobs(name) : delayed ? queue.DelayedJobs(name) : queue.PendingJobs(name);
            if (source.StartsWith("testAll", StringComparison.Ordinal))
            {
                var jobs = reserved ? queue.AllReservedJobs() : delayed ? queue.AllDelayedJobs() : queue.AllPendingJobs();
                Same(jobs.Select(job => job.Name).ToArray()); Same(jobs.Select(job => job.Queue).ToArray()); if (reserved) Same(jobs.Select(job => job.Attempts).ToArray());
            }
            else
            {
                Same(Jobs(null).Select(job => job.Name).ToArray()); Same(Jobs("emails").Select(job => job.Name).ToArray());
                var job = Assert.Single(Jobs(null)); assertions.Add(["inspected", true]); Same(job.Uuid); Same(job.Attempts); Same(job.Queue); Same(job.CreatedAt!.Value.ToUnixTimeSeconds());
            }
        }
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(assertions)), source);
        Assert.Equal(3, queue.Size()); Assert.Equal(1, queue.PendingSize()); Assert.Equal(1, queue.DelayedSize()); Assert.Equal(1, queue.ReservedSize());
        clock.Now = clock.Now.AddSeconds(1); Assert.Equal(2, queue.PendingSize()); Assert.Equal(0, queue.DelayedSize()); Assert.Equal(1, queue.ReservedSize());
    }
    [Fact]
    public void InspectionRetainsCustomPayloadAndUsesStoredAttemptCount()
    {
        var job = InspectedJob.FromPayload("{\"uuid\":\"id\",\"custom\":{\"answer\":42},\"attempts\":8}", 2, "emails");
        Assert.Equal(2, job.Attempts); Assert.Equal(42, job.Payload.GetProperty("custom").GetProperty("answer").GetInt32()); Assert.Null(job.CreatedAt); Assert.Null(job.Name);
        Assert.Equal(8, InspectedJob.FromPayload(job.Payload.GetRawText()).Attempts);
    }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026,1,1,0,0,0,TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
}
