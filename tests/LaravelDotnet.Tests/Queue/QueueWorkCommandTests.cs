using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using LaravelDotnet.Cache;
using LaravelDotnet.Database;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using LaravelDotnet.Queue.Failed;
using LaravelDotnet.Support;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class QueueWorkCommandTests
{
    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-work-command.json")));
    private static Dictionary<string, object?> Map(JsonElement value) => value.EnumerateObject().ToDictionary(pair => pair.Name, pair => pair.Value.ValueKind switch { JsonValueKind.String => (object?)pair.Value.GetString(), JsonValueKind.True => true, JsonValueKind.False => false, _ => throw new InvalidOperationException() });
    public static IEnumerable<object[]> Options()
    {
        using var fixture = Fixture(); foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("name").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Options))]
    public void NativeOptionConstructionAndQueueSelectionReplay(string name, string reference)
    {
        using var native = JsonDocument.Parse(reference); var row = native.RootElement; var options = QueueWorkCommandOptions.FromOptions(Map(row.GetProperty("input")));
        using var services = new ServiceCollection().BuildServiceProvider(); var manager = new QueueManager(services, new QueueManagerOptions().ConfigureConnection("database", "null", Map(row.GetProperty("settings"))));
        var command = new QueueWorkCommand(new Worker(services, manager, new(), new Reporter()), manager, new(), new(new()));
        Assert.Equal(row.GetProperty("queue").GetString(), command.GetQueue("database", options));
        var actual = QueueWorkCommand.GatherWorkerOptions(options); string Text(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture)!;
        var observed = new { name = options.Name, backoff = DataString.Read(actual.Backoff, false), memory = Text(actual.Memory), timeout = Text(actual.Timeout), sleep = Text(actual.Sleep), rest = Text(actual.Rest), maxTries = Text(actual.MaxTries), force = actual.Force, stopWhenEmpty = actual.StopWhenEmpty, stopWhenEmptyFor = Text(actual.StopWhenEmptyFor), maxJobs = Text(actual.MaxJobs), maxTime = Text(actual.MaxTime) };
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("calls")[0].GetProperty("options").GetRawText()), JsonSerializer.SerializeToNode(observed)), name);
    }
    public static IEnumerable<object[]> Durations()
    {
        using var fixture = Fixture(); foreach (var row in fixture.RootElement.GetProperty("durations").EnumerateArray()) yield return [row.GetProperty("milliseconds").GetDouble(), row.GetProperty("text").GetString()!];
    }
    [Theory, MemberData(nameof(Durations))]
    public void NativeHumanRuntimeFormattingReplays(double milliseconds, string expected) => Assert.Equal(expected, QueueWorkCommand.FormatDuration(milliseconds));
    public static IEnumerable<object[]> Integration()
    {
        string[] covered = ["testRunningOneJob", "testRunTimestampOutputWithDefaultAppTimezone", "testRunTimestampOutputWithDifferentLogTimezone", "testRunTimestampOutputWithSameAppDefaultAndQueueLogDefault", "testDaemon", "testWorkerDoesNotFlushStickyConnectionsByDefault", "testWorkerCanFlushStickyConnections", "testMemoryExceeded", "testMaxJobsExceeded", "testMaxTimeExceeded", "testMemoryExitCode", "testDisableLastRestartCheck", "testDisablePauseQueueCheck", "testFailedJobListenerOnlyRunsOnce", "testReleasedJobIsWrittenAsReleased", "testManuallyFailedJobIsOnlyWrittenAsFailed", "testStopReasonIsWritten", "testStopReasonIsWrittenAsJson", "testPausedQueueStatusIsWrittenAsJson"];
        using var fixture = Fixture(); var original = fixture.RootElement.GetProperty("integrationMethods").EnumerateArray().Select(method => method.GetString()!).ToArray();
        Assert.Equal(original.Order(), covered.Order()); foreach (var method in covered) yield return [method];
    }
    [Theory, MemberData(nameof(Integration))]
    public async Task OriginalCommandExecutionAndOutputCasesHaveClrCounterparts(string source)
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open(); var clock = new Clock(); var trace = new Trace(); var reporter = new Reporter();
        var failed = new DatabaseUuidFailedJobProvider(database, clock: clock); failed.CreateRepository();
        using var services = new ServiceCollection().AddSingleton<System.Data.Common.DbConnection>(database).AddSingleton(trace).AddSingleton(clock).AddSingleton<TimeProvider>(clock).AddSingleton<IQueueExceptionReporter>(reporter)
            .AddLaravelFailedJobs(_ => failed).AddLaravelDatabaseQueue(_ => database, _ => new RegisteredQueueCommandCodec().RegisterJson<WorkItem>("work-item"))
            .AddScoped<Worker>(provider => new ControlledWorker(provider, clock)).BuildServiceProvider(validateScopes: true);
        using var scope = services.CreateScope(); var provider = scope.ServiceProvider; var manager = provider.GetRequiredService<QueueManager>();
        var queue = (DatabaseQueue)manager.Connection(); queue.CreateRepository(); var worker = provider.GetRequiredService<Worker>();
        var options = new QueueWorkCommandOptions { Sleep = 0, Timeout = 0, Memory = 1024, StopWhenEmpty = true }; var output = new StringWriter(CultureInfo.InvariantCulture);
        var sticky = source is "testWorkerDoesNotFlushStickyConnectionsByDefault" or "testWorkerCanFlushStickyConnections";
        if (sticky)
        {
            using var schema = database.CreateCommand(); schema.CommandText = "CREATE TABLE users (id INTEGER PRIMARY KEY, name TEXT)"; schema.ExecuteNonQuery();
            worker.FlushStickyConnections = source == "testWorkerCanFlushStickyConnections";
        }
        var timeCase = source.StartsWith("testRunTimestamp", StringComparison.Ordinal); var one = source is "testRunningOneJob" or "testReleasedJobIsWrittenAsReleased" or "testManuallyFailedJobIsOnlyWrittenAsFailed" || timeCase;
        options.Once = one;
        string[] jobs = source switch { "testWorkerDoesNotFlushStickyConnectionsByDefault" or "testWorkerCanFlushStickyConnections" => ["writing"], "testReleasedJobIsWrittenAsReleased" => ["released"], "testManuallyFailedJobIsOnlyWrittenAsFailed" => ["manual-failure"], "testMaxTimeExceeded" => ["third", "first", "second"], _ => timeCase || source is "testPausedQueueStatusIsWrittenAsJson" or "testDisableLastRestartCheck" or "testDisablePauseQueueCheck" or "testFailedJobListenerOnlyRunsOnce" ? ["first"] : ["first", "second"] };
        if (source is "testMemoryExceeded" or "testMemoryExitCode" or "testStopReasonIsWrittenAsJson") options.Memory = 1;
        if (source == "testMemoryExitCode") worker.MemoryExceededExitCode = 0;
        if (source is "testMaxJobsExceeded" or "testDisableLastRestartCheck" or "testDisablePauseQueueCheck") options.MaxJobs = 1;
        if (source == "testMaxTimeExceeded") options.MaxTime = 1;
        if (source is "testStopReasonIsWrittenAsJson" or "testPausedQueueStatusIsWrittenAsJson") { options.Json = true; options.Queue = "high,default"; }
        if (source == "testPausedQueueStatusIsWrittenAsJson") manager.Pause("database", "high");
        if (source == "testDisablePauseQueueCheck") { worker.Pausable = false; manager.Pause("database", "default"); }
        if (source == "testDisableLastRestartCheck")
        {
            worker.Restartable = false; provider.GetRequiredService<EventDispatcher>().Listen<JobProcessed>(_ => provider.GetRequiredService<CacheRepository>().Put("illuminate:queue:restart", 123));
        }
        foreach (var job in jobs) queue.PushCommand(new WorkItem { Kind = job });
        var zone = source == "testRunTimestampOutputWithDifferentLogTimezone" ? TimeZoneInfo.FindSystemTimeZoneById("Europe/Helsinki") : null;
        var command = new QueueWorkCommand(worker, manager, provider.GetRequiredService<EventDispatcher>(), provider.GetRequiredService<CacheRepository>(), clock, zone);
        if (source == "testFailedJobListenerOnlyRunsOnce")
        {
            options.Once = true; var events = provider.GetRequiredService<EventDispatcher>(); var listeners = events.GetListeners<JobFailed>().Count;
            Assert.Equal(0, await command.ExecuteAsync(options, output)); var previous = output.ToString(); queue.PushCommand(new WorkItem { Kind = "failure" });
            output = new StringWriter(CultureInfo.InvariantCulture); Assert.Equal(0, await command.ExecuteAsync(options, output));
            Assert.Equal(2, output.ToString().Split("JobWillFail", StringSplitOptions.None).Length - 1); Assert.DoesNotContain("JobWillFail", previous);
            Assert.Equal(1, failed.Count()); Assert.IsType<InvalidOperationException>(Assert.Single(reporter.Errors)); Assert.Equal(listeners, events.GetListeners<JobFailed>().Count); return;
        }
        var status = await command.ExecuteAsync(options, output); var text = output.ToString();
        Assert.Equal(source is "testMemoryExceeded" or "testStopReasonIsWrittenAsJson" ? 12 : 0, status);
        if (source == "testRunningOneJob") { Assert.Equal(new[] { "first" }, trace.Runs); Assert.Equal(1, queue.Size()); }
        else if (timeCase) { Assert.Single(trace.Runs); Assert.Contains(source == "testRunTimestampOutputWithDifferentLogTimezone" ? "2023-01-18 12:10:11" : "2023-01-18 10:10:11", text); }
        else if (source == "testReleasedJobIsWrittenAsReleased") { Assert.Contains("RELEASED", text); Assert.DoesNotContain("DONE", text); Assert.Equal(1, queue.DelayedSize()); }
        else if (source == "testManuallyFailedJobIsOnlyWrittenAsFailed") { Assert.Contains("FAIL", text); Assert.DoesNotContain("DONE", text); Assert.Equal(1, failed.Count()); }
        else if (source == "testStopReasonIsWrittenAsJson") Assert.Contains("\"connection\":\"database\",\"queue\":\"high,default\",\"status\":\"stopped\",\"reason\":\"memory\",\"exit_code\":12", text);
        else if (source == "testPausedQueueStatusIsWrittenAsJson") { Assert.Contains("\"connection\":\"database\",\"queue\":\"high\",\"status\":\"paused\"", text); Assert.Equal(new[] { "first" }, trace.Runs); }
        else if (source is "testMemoryExceeded" or "testMaxJobsExceeded" or "testMemoryExitCode") { Assert.Equal(new[] { "first" }, trace.Runs); Assert.Equal(1, queue.Size()); }
        else if (source == "testMaxTimeExceeded") { Assert.Equal(new[] { "third" }, trace.Runs); Assert.Equal(2, queue.Size()); }
        else { Assert.Equal(jobs, trace.Runs); Assert.Equal(0, queue.Size()); }
        if (source == "testStopReasonIsWritten") Assert.Contains("Queue empty", text);
        if (source is "testDisableLastRestartCheck" or "testDisablePauseQueueCheck") Assert.Equal(WorkerStopReason.MaxJobsExceeded, worker.LastStopReason);
        if (sticky) { Assert.Equal(1, new SqliteQueryBuilder("users").Count(database)); Assert.Equal(!worker.FlushStickyConnections, database.HasModifiedRecords()); }
        Assert.Empty(reporter.Errors);
    }
    [Fact]
    public void NativeConnectionModificationStateReplaysAcrossActualSqliteQueries()
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open();
        using (var schema = database.CreateCommand()) { schema.CommandText = "CREATE TABLE records (id INTEGER PRIMARY KEY, value TEXT)"; schema.ExecuteNonQuery(); }
        using var native = Fixture();
        foreach (var row in native.RootElement.GetProperty("modifications").EnumerateArray())
        {
            var operation = row.GetProperty("operation").GetString(); var failed = false; var query = new SqliteQueryBuilder("records");
            try
            {
                switch (operation)
                {
                    case "initial": break;
                    case "insert": query.Insert(database, new Dictionary<string, object?> { ["id"] = 1, ["value"] = "first" }); break;
                    case "read": query.Get(database); break;
                    case "forget" or "forget-again" or "forget-after-failure" or "forget-after-delete" or "forget-before-returning" or "reset": database.ForgetRecordModificationState(); break;
                    case "update-empty": query.Where("id", 99).Update(database, new Dictionary<string, object?> { ["value"] = "unused" }); break;
                    case "update-hit": query.Where("id", 1).Update(database, new Dictionary<string, object?> { ["value"] = "second" }); break;
                    case "delete-empty": query.Where("id", 99).Delete(database); break;
                    case "ignore-existing": query.InsertOrIgnore(database, new Dictionary<string, object?> { ["id"] = 1, ["value"] = "ignored" }); break;
                    case "returning-ignore": query.InsertOrIgnoreReturning(database, new Dictionary<string, object?> { ["id"] = 1, ["value"] = "ignored" }, uniqueBy: ["id"]); break;
                    case "insert-failure": query.Insert(database, new Dictionary<string, object?> { ["id"] = 1, ["value"] = "duplicate" }); break;
                    case "insert-using-empty": query.InsertUsing(database, ["id", "value"], new SqliteQueryBuilder("records").Select("id", "value").Where("id", 99)); break;
                    case "delete-hit": query.Where("id", 1).Delete(database); break;
                    case "insert-id": query.InsertGetId(database, new Dictionary<string, object?> { ["value"] = "new" }); break;
                    case "returning-insert": query.InsertOrIgnoreReturning(database, new Dictionary<string, object?> { ["id"] = 2, ["value"] = "returned" }, uniqueBy: ["id"]); break;
                    case "upsert": query.Upsert(database, [new Dictionary<string, object?> { ["id"] = 1, ["value"] = "upserted" }], ["id"], ["value"]); break;
                    default: throw new InvalidOperationException(operation);
                }
            }
            catch (SqliteException) when (operation == "insert-failure") { failed = true; }
            Assert.Equal(row.GetProperty("failed").GetBoolean(), failed);
            Assert.True(row.GetProperty("modified").GetBoolean() == database.HasModifiedRecords(), operation);
            Assert.Equal(row.GetProperty("rows").GetInt64(), new SqliteQueryBuilder("records").Count(database));
        }
    }
    [Fact]
    public void ScopedConnectionResetPreservesOtherConnectionsAndTheirOwnership()
    {
        using var first = new SqliteConnection("Data Source=:memory:"); first.Open(); using var other = new SqliteConnection("Data Source=:memory:"); other.Open();
        first.RecordsHaveBeenModified(); other.RecordsHaveBeenModified(); var registry = new DatabaseConnectionRegistry(); registry.Register(first); registry.Register(first);
        first.RecordsHaveBeenModified(false); Assert.True(first.HasModifiedRecords()); registry.ForgetRecordModificationState();
        Assert.False(first.HasModifiedRecords()); Assert.True(other.HasModifiedRecords()); Assert.Equal(System.Data.ConnectionState.Open, first.State);
    }
    [Fact]
    public async Task OutputFailureAndQuietRunsReleaseOnlyTheirOwnListeners()
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open();
        using var services = new ServiceCollection().AddSingleton(new Trace()).AddSingleton(new Clock()).AddLaravelDatabaseQueue(_ => database, _ => new RegisteredQueueCommandCodec().RegisterJson<WorkItem>("work-item"))
            .AddScoped<Worker>(provider => new ControlledWorker(provider, provider.GetRequiredService<Clock>())).BuildServiceProvider(); using var scope = services.CreateScope();
        var provider = scope.ServiceProvider; var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository(); queue.PushCommand(new WorkItem { Kind = "first" });
        var events = provider.GetRequiredService<EventDispatcher>(); var unrelated = 0; events.Listen<JobProcessing>(_ => unrelated++); var count = events.GetListeners<JobProcessing>().Count;
        var command = provider.GetRequiredService<QueueWorkCommand>();
        await command.ExecuteAsync(new() { Once = true, Sleep = 0 }, new BrokenWriter());
        Assert.Equal(count, events.GetListeners<JobProcessing>().Count); Assert.Equal(1, unrelated);
        queue.PushCommand(new WorkItem { Kind = "second" }); var output = new StringWriter(); await command.ExecuteAsync(new() { Once = true, Quiet = true }, output);
        Assert.Equal("", output.ToString()); Assert.Equal(2, unrelated); Assert.Equal(count, events.GetListeners<JobProcessing>().Count);
        queue.PushCommand(new WorkItem { Kind = "third" });
        var worker = Assert.IsType<ControlledWorker>(provider.GetRequiredService<Worker>()); worker.FailMemoryCheck = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => command.ExecuteAsync(new() { Sleep = 0, Timeout = 0 }, new StringWriter()).AsTask());
        worker.FailMemoryCheck = false;
        Assert.Equal(count, events.GetListeners<JobProcessing>().Count); Assert.Equal(3, unrelated);
        queue.PushCommand(new WorkItem { Kind = "fourth" }); await command.ExecuteAsync(new() { Once = true, Quiet = true }, output);
        Assert.Equal(4, unrelated); Assert.Equal(0, queue.Size());
    }
    private sealed class BrokenWriter : StringWriter { public override void WriteLine(string? value) => throw new IOException("output"); }
    private sealed class Reporter : IQueueExceptionReporter { public List<Exception> Errors { get; } = []; public void Report(Exception error) => Errors.Add(error); }
    private sealed class ControlledWorker : Worker
    {
        public bool FailMemoryCheck { get; set; }
        public ControlledWorker(IServiceProvider provider, Clock clock) : base(provider, provider.GetRequiredService<QueueManager>(), provider.GetRequiredService<EventDispatcher>(), provider.GetRequiredService<IQueueExceptionReporter>(), clock)
        { SetDatabaseConnections(provider.GetRequiredService<DatabaseConnectionRegistry>()); }
        protected override double CurrentMemoryUsage() => FailMemoryCheck ? throw new InvalidOperationException("Memory probe failed.") : 64;
    }
    public sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2023, 1, 18, 10, 10, 11, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
    public sealed class Trace { public List<string> Runs { get; } = []; }
    public sealed class WorkItem : IInteractsWithQueue
    {
        public string Kind { get; set; } = "first";
        [JsonIgnore] public QueueJob? Job { get; set; }
        public string DisplayName() => Kind == "failure" ? "JobWillFail" : Kind + "Job";
        public void Handle(Trace trace, Clock clock, IServiceProvider services)
        {
            trace.Runs.Add(Kind);
            if (Kind == "third") clock.Now = clock.Now.AddSeconds(1);
            if (Kind == "writing") new SqliteQueryBuilder("users").Insert(services.GetRequiredService<System.Data.Common.DbConnection>(), new Dictionary<string, object?> { ["name"] = "BigT" });
            if (Kind == "released") Job!.Release(30);
            if (Kind == "manual-failure") Job!.Fail(new InvalidOperationException("Manually failed."));
            if (Kind == "failure") throw new InvalidOperationException("Job failure.");
        }
    }
}
