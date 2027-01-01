using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Queue.Failed;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class FailedJobProviderReferenceTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "failed-job-providers.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("kind").GetString()!, row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalSqliteAssertionsReplay(string kind, string source, string json)
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var uuid = kind == "uuid"; var clock = new Clock();
        DatabaseFailedJobProvider provider = uuid ? new DatabaseUuidFailedJobProvider(db, clock: clock) : new DatabaseFailedJobProvider(db, clock: clock);
        if (uuid) { using var schema = db.CreateCommand(); schema.CommandText = "CREATE TABLE failed_jobs(uuid TEXT PRIMARY KEY,connection TEXT,queue TEXT,payload TEXT,exception TEXT,failed_at TEXT)"; schema.ExecuteNonQuery(); } else provider.CreateRepository();
        var assertions = new List<object?[]>(); var next = 0;
        void Same(object? value) => assertions.Add(["same", value]);
        void Count(int value) => assertions.Add(["count", value]);
        void Empty<T>(IEnumerable<T> values) { Assert.Empty(values); assertions.Add(["empty", true]); }
        void Null(object? value) { Assert.Null(value); assertions.Add(["null", true]); }
        void NotNull(object? value) { Assert.NotNull(value); assertions.Add(["notNull", true]); }
        void Bool(bool value) => assertions.Add([value ? "true" : "false", value]);
        object Add(string connection = "database", string queue = "default", DateTimeOffset? at = null)
        {
            var saved = clock.Now; if (at is not null) clock.Now = at.Value;
            try { return provider.Log(connection, queue, JsonSerializer.Serialize(new { uuid = "uuid-" + ++next }), new InvalidOperationException("Whoops!")); } finally { clock.Now = saved; }
        }
        void Records(int count) { for (var index = 0; index < count; index++) Add(at: clock.Now.AddDays(-10)); }
        void Four() { Add("connection-1", "queue-1"); Add("connection-1", "queue-1"); Add("connection-2", "queue-2"); Add("connection-2", "queue-2"); }
        switch (source)
        {
            case "testNonIntegerFailedJobIdsAreCastToStrings":
                using (var adapted = new StringableIdConnection(new SqliteConnection("Data Source=:memory:")))
                {
                    adapted.Open(); using (var setup = adapted.CreateCommand()) { setup.CommandText = "CREATE TABLE failed_jobs(id INTEGER); INSERT INTO failed_jobs VALUES(3),(4)"; setup.ExecuteNonQuery(); }
                    var ids = new DatabaseFailedJobProvider(adapted).Ids(); Assert.Equal("4", Assert.IsType<string>(ids[0])); Assert.Equal(3L, Assert.IsType<long>(ids[1])); Assert.Equal(1, adapted.ConvertedIds); Same(ids); Assert.Contains("order by \"id\" desc", Assert.Single(adapted.Queries), StringComparison.OrdinalIgnoreCase);
                }
                break;
            case "testCanGetAllFailedJobIds": Empty(provider.Ids()); Records(4); Count(provider.Ids().Count); Same(provider.Ids()); break;
            case "testCanGetAllFailedJobs": Empty(provider.All()); Records(4); Count(provider.All().Count); Same(provider.All()[1].Id); Same(provider.All()[1].Queue); break;
            case "testCanRetrieveFailedJobsById": Records(2); NotNull(provider.Find(1)); NotNull(provider.Find(2)); Null(provider.Find(3)); break;
            case "testCanRemoveFailedJobsById": Records(1); Bool(provider.Forget(2)); Same(provider.Count()); Bool(provider.Forget(1)); Same(provider.Count()); break;
            case "testGettingIdsOfAllFailedJobs": Four(); Same(provider.Ids()); Same(provider.Ids("queue-1")); Same(provider.Ids("queue-2")); break;
            case "testGettingAllFailedJobs": Empty(provider.All()); Four(); Count(provider.All().Count); Same(provider.All().Select(job => job.Id).ToArray()); break;
            case "testFindingFailedJobsById": Add("connection-1", "queue-1"); Null(provider.Find("uuid-2")); Same(provider.Find("uuid-1")!.Id); Same(provider.Find("uuid-1")!.Queue); Same(provider.Find("uuid-1")!.Connection); break;
            case "testRemovingJobsById": Add("connection-1", "queue-1"); NotNull(provider.Find("uuid-1")); provider.Forget("uuid-1"); Null(provider.Find("uuid-1")); break;
            case "testRemovingAllFailedJobs": Add("connection-1", "queue-1"); Add("connection-2", "queue-2"); Count(provider.All().Count); provider.Flush(); Empty(provider.All()); break;
            case "testCanPruneFailedJobs": clock.Now = Date(2024,4,28); Add(at: Date(2024,4,24)); Add(at: Date(2024,4,26)); foreach (var day in new[] {23,25,30}) { provider.Prune(Date(2024,4,day)); Same(provider.Count()); } break;
            case "testCanPruneFailedJobsWithRelativeHoursAndMinutes": Add(at: Date(2025,8,24,11,45)); Add(at: Date(2025,8,24,13)); provider.Prune(Date(2025,8,24,11,45)); Same(provider.Count()); provider.Prune(Date(2025,8,24,14)); Same(provider.Count()); break;
            case "testPruningFailedJobs": clock.Now = Date(2024,4,28); Add("connection-1","queue-1"); Add("connection-2","queue-2"); provider.Prune(Date(2024,4,26)); Count(provider.All().Count); provider.Prune(Date(2024,4,30)); Empty(provider.All()); break;
            case "testPruningFailedJobsWithRelativeHoursAndMinutes": clock.Now = Date(2025,8,24,12,30); Add("connection-1","queue-1"); Add("connection-2","queue-2"); provider.Prune(clock.Now); Count(provider.All().Count); provider.Prune(Date(2025,8,24,13)); Empty(provider.All()); break;
            case "testCanFlushFailedJobs": Records(1); provider.Flush(); Same(provider.Count()); Records(1); provider.Flush(15*24); Same(provider.Count()); Records(1); provider.Flush(10*24); Same(provider.Count()); break;
            case "testCanFlushFailedJobsForASingleQueue": Add(queue:"emails"); Add(queue:"emails"); Add(); provider.Flush(queue:"emails"); Same(provider.Count()); Same(provider.All().Single().Queue); break;
            case "testCanFlushFailedJobsForASingleQueueByHours": Add(queue:"emails",at:clock.Now.AddDays(-10)); Add(queue:"emails",at:clock.Now.AddDays(-1)); Add(at:clock.Now.AddDays(-10)); provider.Flush(5*24,"emails"); Same(provider.Count()); Same(provider.Count(queue:"emails")); Same(provider.Count(queue:"default")); break;
            case "testCanProperlyLogFailedJob": var failure = new InvalidOperationException("Whoops! \uFFFD"); provider.Log("database","default","{\"uuid\":\"log\"}",failure); Same(provider.Count()); Assert.Equal(failure.ToString(),provider.All().Single().Exception); Same("<exception>"); break;
            case "testJobsCanBeCounted": Same(provider.Count()); Add("connection-1","queue-1"); Same(provider.Count()); Add("connection-1","queue-1"); Add("connection-2","queue-2"); Same(provider.Count()); break;
            case "testJobsCanBeCountedByConnection": Add("connection-1"); Add("connection-2"); Same(provider.Count("connection-1")); Same(provider.Count("connection-2")); Add("connection-1"); Same(provider.Count("connection-1")); Same(provider.Count("connection-2")); break;
            case "testJobsCanBeCountedByQueue": Add(queue:"queue-1"); Add(queue:"queue-2"); Same(provider.Count(queue:"queue-1")); Same(provider.Count(queue:"queue-2")); Add(queue:"queue-1"); Same(provider.Count(queue:"queue-1")); Same(provider.Count(queue:"queue-2")); break;
            case "testJobsCanBeCountedByQueueAndConnection": Add("connection-1","queue-99"); Add("connection-1","queue-99"); Add("connection-2","queue-99"); Add("connection-1","queue-1"); Add("connection-2","queue-1"); Add("connection-2","queue-1"); Same(provider.Count("connection-1","queue-99")); Same(provider.Count("connection-2","queue-99")); Same(provider.Count("connection-1","queue-1")); Same(provider.Count("connection-2","queue-1")); break;
            default: throw new InvalidOperationException(source);
        }
        using var expected = JsonDocument.Parse(json);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.RootElement.GetProperty("assertions").GetRawText()), JsonSerializer.SerializeToNode(assertions)), JsonSerializer.Serialize(assertions));
    }
    private static DateTimeOffset Date(int year,int month,int day,int hour=0,int minute=0) => new(year,month,day,hour,minute,0,TimeSpan.Zero);
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = Date(2026,1,1); public override DateTimeOffset GetUtcNow() => Now; }
}
