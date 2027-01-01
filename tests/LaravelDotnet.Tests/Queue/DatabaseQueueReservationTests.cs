using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class DatabaseQueueReservationTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "database-queue-inspection.json")));
        var selected = new[] { "testAvailableAndUnReservedJobsArePopped", "testPoppedJobsIncrementAttempts", "testJobIsNotFailedWhenReservingItThrowsAConcurrencyError", "testJobIsFailedWhenReservingItThrowsAnotherError", "testThatQueueCanBeCleared", "testUnavailableJobsAreNotPopped", "testThatReservedAndExpiredJobsArePopped", "testThatReservedJobsAreNotPopped" };
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) if (selected.Contains(row.GetProperty("source").GetString())) yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalReservationAssertionsReplay(string source, string expected)
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var clock = new Clock(); var events = new EventDispatcher(); var failures = 0;
        events.Listen<LaravelDotnet.Queue.Events.JobFailed>(_ => failures++);
        var queue = new DatabaseQueue(db, clock: clock, events: events); queue.CreateRepository(); var now = clock.Now.ToUnixTimeSeconds();
        var assertions = new List<object?[]>(); void Same(object? value) => assertions.Add(["same", value]); void Equal(object? value) => assertions.Add(["equal", value]);
        var errorCase = source.Contains("Throws", StringComparison.Ordinal); var name = errorCase ? "default" : "mock_queue_name";
        long? reserved = source is "testThatReservedJobsAreNotPopped" or "testThatQueueCanBeCleared" ? now + 86400 : source == "testThatReservedAndExpiredJobsArePopped" ? now - 86400 : null;
        var available = source == "testUnavailableJobsAreNotPopped" ? now + 60 : source == "testThatReservedAndExpiredJobsArePopped" ? now + 86400 : now - 1;
        queue.GetTable().Insert(db, new Dictionary<string, object?> { ["id"] = 1, ["queue"] = name, ["payload"] = errorCase ? "{\"uuid\":\"failure\",\"job\":\"foo\",\"data\":[]}" : "mock_payload", ["attempts"] = 0, ["reserved_at"] = reserved, ["available_at"] = available, ["created_at"] = now });
        if (source == "testThatQueueCanBeCleared")
        {
            queue.PushRaw("mock_payload 2", name); Equal(queue.Clear(name)); Equal(queue.Size());
        }
        else if (errorCase)
        {
            var concurrency = source.Contains("Concurrency", StringComparison.Ordinal);
            using (var trigger = db.CreateCommand()) { trigger.CommandText = "create trigger reserve_job before update on jobs begin select raise(abort, '" + (concurrency ? "database is locked" : "attempts out of range") + "'); end"; trigger.ExecuteNonQuery(); }
            var error = Assert.Throws<SqliteException>(() => queue.Pop());
            if (concurrency) { Assert.Contains("database is locked", error.Message); assertions.Add(["contains", "database is locked"]); }
            Same(queue.TotalSize()); Same(failures);
        }
        else
        {
            var job = queue.Pop(name);
            if (source == "testPoppedJobsIncrementAttempts") { Equal(queue.GetTable().Get(db).Single()["attempts"]); Equal(job!.Attempts); }
            else if (source is "testUnavailableJobsAreNotPopped" or "testThatReservedJobsAreNotPopped") { Assert.Null(job); assertions.Add(["null", true]); }
            else { Assert.NotNull(job); assertions.Add(["notNull", true]); }
        }
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(assertions)), source);
    }
    [Fact]
    public void ReleaseRetainsPayloadAndAttemptsAndHonorsRetryBoundary()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var clock = new Clock(); var queue = new DatabaseQueue(db, table: "queue jobs", clock: clock); queue.CreateRepository();
        var original = queue.PushRaw("{\"uuid\":\"raw\",\"custom\":42}"); var job = Assert.IsType<DatabaseJob>(queue.Pop());
        Assert.Equal(original.ToString(), job.Id); Assert.Equal("raw", job.Uuid); Assert.Equal(1, job.Attempts); Assert.Null(queue.Pop());
        clock.Now = clock.Now.AddSeconds(59); Assert.Null(queue.Pop()); clock.Now = clock.Now.AddSeconds(1);
        var retry = Assert.IsType<DatabaseJob>(queue.Pop()); Assert.Equal(2, retry.Attempts); retry.Release(5); Assert.True(retry.IsReleased);
        Assert.Equal(1, queue.TotalSize()); Assert.Null(queue.Pop()); clock.Now = clock.Now.AddSeconds(5);
        var released = Assert.IsType<DatabaseJob>(queue.Pop()); Assert.NotEqual(retry.Id, released.Id); Assert.Equal(retry.RawBody, released.RawBody); Assert.Equal(3, released.Attempts);
        released.Delete(); Assert.True(released.IsDeleted); Assert.Equal(0, queue.TotalSize());
    }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026,1,1,0,0,0,TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
    [Fact]
    public void FailedReleaseRollsBackDeletionAndKeepsReservedRecord()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var queue = new DatabaseQueue(db); queue.CreateRepository();
        queue.PushRaw("{\"uuid\":\"rollback\"}"); var job = Assert.IsType<DatabaseJob>(queue.Pop());
        using (var trigger = db.CreateCommand()) { trigger.CommandText = "CREATE TRIGGER deny_release BEFORE INSERT ON jobs BEGIN SELECT RAISE(ABORT,'cannot insert'); END"; trigger.ExecuteNonQuery(); }
        Assert.Throws<SqliteException>(() => job.Release(5)); Assert.Equal(1, queue.ReservedSize());
        Assert.Equal(job.Record.Id, queue.GetTable().Get(db).Single()["id"]);
    }
    [Fact]
    public async Task SeparateConnectionsCannotClaimTheSameUnexpiredJob()
    {
        var path = Path.Combine(Path.GetTempPath(), "laravel-queue-" + Guid.NewGuid().ToString("N") + ".db");
        var connectionString = "Data Source=" + path + ";Pooling=False;Default Timeout=5";
        try
        {
            using (var setup = new SqliteConnection(connectionString)) { setup.Open(); var queue = new DatabaseQueue(setup); queue.CreateRepository(); queue.PushRaw("raw"); }
            using var ready = new CountdownEvent(2); using var start = new ManualResetEventSlim();
            Task<DatabaseJob?> Claim() => Task.Run(() => { using var db = new SqliteConnection(connectionString); db.Open(); ready.Signal(); start.Wait(); return new DatabaseQueue(db).Pop(); });
            var first = Claim(); var second = Claim(); var bothReady = ready.Wait(TimeSpan.FromSeconds(10)); start.Set(); Assert.True(bothReady);
            var jobs = await Task.WhenAll(first, second); Assert.Single(jobs, job => job is not null);
            using var check = new SqliteConnection(connectionString); check.Open(); var row = new DatabaseQueue(check).GetTable().Get(check).Single(); Assert.Equal(1L, row["attempts"]); Assert.NotNull(row["reserved_at"]);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
