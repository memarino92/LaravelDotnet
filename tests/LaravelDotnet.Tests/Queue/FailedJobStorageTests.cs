using LaravelDotnet.Bus;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Failed;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class FailedJobStorageTests
{
    [Fact]
    public void RegisteredSyncFailurePersistsOriginalErrorPayloadAndQueueExactlyOnce()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var repository = new DatabaseUuidFailedJobProvider(db); repository.CreateRepository();
        using var root = new ServiceCollection().AddLaravelSyncQueue().AddLaravelFailedJobs(_ => repository).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var failure = new InvalidOperationException("original failure"); Command.Error = failure;
        string? failureText = null;
        scope.ServiceProvider.GetRequiredService<LaravelDotnet.Events.EventDispatcher>().Listen<LaravelDotnet.Queue.Events.JobFailed>(value => { failureText = value.Exception.ToString(); });
        Assert.Same(failure, Record.Exception(() => scope.ServiceProvider.GetRequiredService<BusDispatcher>().Dispatch(new Command().OnQueue("reports"))));
        var stored = Assert.Single(repository.All()); Assert.Equal("sync", stored.Connection); Assert.Equal("sync", stored.Queue); Assert.Equal(failureText, stored.Exception);
        using var payload = System.Text.Json.JsonDocument.Parse(stored.Payload); Assert.Equal(payload.RootElement.GetProperty("uuid").GetString(), stored.Id);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChunkedPruningAndQuotedTablesRetainBoundaryRows(bool uuid)
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var clock = new Clock();
        DatabaseFailedJobProvider repository = uuid ? new DatabaseUuidFailedJobProvider(db, "failed jobs", clock) : new DatabaseFailedJobProvider(db, "failed jobs", clock); repository.CreateRepository();
        using (var insert = db.CreateCommand()) { insert.CommandText = "WITH RECURSIVE rows(n) AS (VALUES(1) UNION ALL SELECT n+1 FROM rows WHERE n<1005) INSERT INTO \"failed jobs\" (" + (uuid ? "uuid," : "") + "connection,queue,payload,exception,failed_at) SELECT " + (uuid ? "'uuid-'||n," : "") + "'db','q','{}','failure','2025-01-01 00:00:00' FROM rows"; insert.ExecuteNonQuery(); }
        var id = repository.Log("db", "q", "{\"uuid\":\"boundary\"}", new Exception("boundary"));
        Assert.Equal(1005, repository.Prune(clock.Now)); Assert.NotNull(repository.Find(id)); Assert.Equal(1, repository.Count());
        repository.Flush(0, "q"); Assert.Empty(repository.All());
    }
    [Fact]
    public void NumericProviderCastsNonIntegerIdsToStrings()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        using (var setup = db.CreateCommand()) { setup.CommandText = "CREATE TABLE external_ids(id NUMERIC,connection TEXT,queue TEXT,payload TEXT,exception TEXT,failed_at TEXT); INSERT INTO external_ids VALUES(4.5,'db','q','{}','error','2026-01-01 00:00:00'),(3,'db','q','{}','error','2026-01-01 00:00:00')"; setup.ExecuteNonQuery(); }
        Assert.Equal(new object?[] { "4.5", 3L }, new DatabaseFailedJobProvider(db, "external_ids").Ids());
    }
    [Fact]
    public void FailureRecordsSurviveReopeningTheApplicationOwnedDatabase()
    {
        var path = Path.Combine(Path.GetTempPath(), "laravel-failed-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            var connectionString = "Data Source=" + path + ";Pooling=False";
            using (var db = new SqliteConnection(connectionString)) { db.Open(); var repository = new DatabaseUuidFailedJobProvider(db); repository.CreateRepository(); Assert.Equal("reopen", repository.Log("db", "q", "{\"uuid\":\"reopen\"}", new Exception("persisted"))); }
            using (var db = new SqliteConnection(connectionString)) { db.Open(); var repository = new DatabaseUuidFailedJobProvider(db); var job = Assert.IsType<FailedJob>(repository.Find("reopen")); Assert.Equal("q", job.Queue); Assert.Contains("persisted", job.Exception); Assert.True(repository.Forget("reopen")); }
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026,1,1,0,0,0,TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Command : Queueable, IShouldQueue { public static Exception? Error; public void Handle() => throw Error!; }
}
