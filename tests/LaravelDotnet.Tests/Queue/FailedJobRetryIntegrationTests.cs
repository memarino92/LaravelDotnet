using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Bus;
using LaravelDotnet.Encryption;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using LaravelDotnet.Queue.Failed;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class FailedJobRetryIntegrationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DatabaseRetryPreservesTheBodyRefreshesTheWindowAndDeliversThroughTheWorker(bool encrypted)
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open();
        var clock = new Clock(); var trace = new Trace(); var codec = Codec(); var encryption = new Encrypter(Encrypter.GenerateKey("aes-256-cbc"), "aes-256-cbc");
        using var root = new ServiceCollection().AddSingleton<TimeProvider>(clock).AddSingleton(trace).AddLaravelEncryption(encryption)
            .AddLaravelDatabaseQueue(_ => database, _ => codec).AddLaravelFailedJobs(_ => new DatabaseFailedJobProvider(database, clock: clock)).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider;
        var queue = (DatabaseQueue)services.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository();
        var failures = (DatabaseFailedJobProvider)services.GetRequiredService<IFailedJobProvider>(); failures.CreateRepository();
        services.GetRequiredService<QueueDispatchContext>().AddHidden("trace", "retained");
        queue.PushCommand(new RetryJob { Value = "delivered", ShouldBeEncrypted = encrypted }, "mail");
        var original = queue.Pop("mail")!; var payload = JsonNode.Parse(original.RawBody)!; original.Delete();
        payload["attempts"] = 6; payload["retryUntil"] = 0;
        var command = payload["data"]!["command"]!.GetValue<string>(); var id = failures.Log("database", "mail", payload.ToJsonString(), new Exception("old failure"));
        clock.Now = clock.Now.AddHours(1); var observed = false;
        services.GetRequiredService<EventDispatcher>().Listen<JobRetryRequested>(value => { Assert.NotNull(failures.Find(id)); Assert.Equal(0, queue.Size("mail")); Assert.Equal(6, JsonNode.Parse(value.Job.Payload)!["attempts"]!.GetValue<int>()); observed = true; });
        Assert.Equal(new FailedJobRetryResult(1, 0), services.GetRequiredService<FailedJobRetrier>().Retry(new FailedJobRetryOptions { Ids = [id] }));
        Assert.True(observed); Assert.Null(failures.Find(id));
        var delivery = queue.Pop("mail")!; var retried = JsonNode.Parse(delivery.RawBody)!;
        Assert.Equal(0, retried["attempts"]!.GetValue<int>()); Assert.Equal(clock.Now.ToUnixTimeSeconds() + 90, retried["retryUntil"]!.GetValue<long>());
        Assert.Equal(command, retried["data"]!["command"]!.GetValue<string>()); Assert.True(JsonNode.DeepEquals(payload["hiddenContext"], retried["hiddenContext"]));
        await services.GetRequiredService<Worker>().ProcessAsync("database", delivery);
        Assert.Equal(new[] { "delivered" }, trace.Values); Assert.Equal(0, queue.Size("mail"));
    }

    [Fact]
    public void DatabaseRetryUsesItsConstructorOwnedEncrypterWithoutAnApplicationScope()
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open(); var clock = new Clock();
        var encryption = new Encrypter(Encrypter.GenerateKey("aes-256-cbc"), "aes-256-cbc");
        var queue = new DatabaseQueue(database, codec: Codec(), encrypter: encryption, clock: clock); queue.CreateRepository();
        queue.PushCommand(new RetryJob { ShouldBeEncrypted = true }); var original = queue.Pop()!;
        var payload = JsonNode.Parse(original.RawBody)!; original.Delete(); payload["retryUntil"] = 0;
        var failures = new DatabaseFailedJobProvider(database); failures.CreateRepository(); var id = failures.Log("database", "default", payload.ToJsonString(), new Exception());
        new FailedJobRetrier(failures, _ => queue, clock: clock).Retry(new FailedJobRetryOptions { Ids = [id] });
        var retried = JsonNode.Parse(queue.Pop()!.RawBody)!;
        Assert.Equal(payload["data"]!["command"]!.GetValue<string>(), retried["data"]!["command"]!.GetValue<string>());
        Assert.Equal(clock.Now.ToUnixTimeSeconds() + 90, retried["retryUntil"]!.GetValue<long>());
    }

    [Fact]
    public void DatabasePushFailureKeepsTheStoredFailure()
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open(); var queue = new DatabaseQueue(database); queue.CreateRepository();
        var failures = new DatabaseFailedJobProvider(database); failures.CreateRepository();
        var id = failures.Log("database", "mail", "{\"uuid\":\"failed\",\"job\":\"handler\",\"attempts\":4}", new Exception());
        using var trigger = database.CreateCommand(); trigger.CommandText = "CREATE TRIGGER reject_retry BEFORE INSERT ON jobs BEGIN SELECT RAISE(FAIL, 'retry rejected'); END"; trigger.ExecuteNonQuery();
        Assert.Contains("retry rejected", Assert.Throws<SqliteException>(() => new FailedJobRetrier(failures, _ => queue).Retry(new FailedJobRetryOptions { Ids = [id] })).Message);
        Assert.NotNull(failures.Find(id)); Assert.Equal(0, queue.Size("mail"));
    }

    [Fact]
    public void SqsRetryUsesTheOriginalPayloadForFifoOptionsAndSendsTheRefreshedBody()
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open();
        using var handler = new SqsQueueTests.ScriptedHandler(); using var client = SqsQueueTests.Client(handler);
        handler.Replies.Enqueue("{\"MessageId\":\"first\"}"); handler.Replies.Enqueue("{\"MessageId\":\"retry\"}"); var clock = new Clock();
        using var root = new ServiceCollection().AddSingleton<TimeProvider>(clock).AddLaravelSqsQueue(_ => client, _ => Codec(), defaultQueue: "mail.fifo", prefix: "https://sqs.us-east-1.amazonaws.com/123")
            .AddLaravelFailedJobs(_ => new DatabaseFailedJobProvider(database)).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider; var queue = (SqsQueue)services.GetRequiredService<QueueManager>().Connection();
        ((IQueue)queue).Push(new RetryJob { Value = "fifo", MessageGroup = "billing" });
        var payload = JsonNode.Parse(handler.Requests[0].Body["MessageBody"]!.GetValue<string>())!; payload["attempts"] = 7; payload["retryUntil"] = 0;
        var failures = (DatabaseFailedJobProvider)services.GetRequiredService<IFailedJobProvider>(); failures.CreateRepository(); var id = failures.Log("sqs", "mail.fifo", payload.ToJsonString(), new Exception());
        services.GetRequiredService<FailedJobRetrier>().Retry(new FailedJobRetryOptions { Ids = [id] });
        var sent = handler.Requests[1].Body; var body = JsonNode.Parse(sent["MessageBody"]!.GetValue<string>())!;
        Assert.True(handler.Signed); Assert.Equal("7", sent["MessageDeduplicationId"]!.GetValue<string>()); Assert.Equal("billing", sent["MessageGroupId"]!.GetValue<string>());
        Assert.Equal(0, body["attempts"]!.GetValue<int>()); Assert.Equal(clock.Now.ToUnixTimeSeconds() + 90, body["retryUntil"]!.GetValue<long>());
        Assert.Equal(payload["data"]!["command"]!.GetValue<string>(), body["data"]!["command"]!.GetValue<string>()); Assert.Null(failures.Find(id));
    }

    [Fact]
    public void NativeRangeSelectionsPreserveIdTypesAndFiltering()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-retries.json")));
        foreach (var vector in fixture.RootElement.GetProperty("ranges").EnumerateArray())
        {
            var failures = new Provider();
            new FailedJobRetrier(failures, _ => new NullQueue()).Retry(new FailedJobRetryOptions { Ranges = vector.GetProperty("input").EnumerateArray().Select(item => item.GetString()!).ToArray() });
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(vector.GetProperty("ids").GetRawText()), JsonSerializer.SerializeToNode(failures.Lookups)));
        }
    }

    [Fact]
    public void OutOfRangeNumericSelectionsFailBeforeLookingUpAJob()
    {
        var failures = new Provider();
        Assert.Throws<ArgumentOutOfRangeException>(() => new FailedJobRetrier(failures, _ => new NullQueue()).Retry(new FailedJobRetryOptions { Ranges = ["9223372036854775808-9223372036854775809"] }));
        Assert.Empty(failures.Lookups);
    }

    [Fact]
    public void UnknownAliasesCanBeRequeuedButMalformedFormatsCannot()
    {
        var queue = new CaptureQueue(); var codec = new RegisteredQueueCommandCodec();
        var body = "{\"format\":\"laraveldotnet-command-v1\",\"alias\":\"unregistered\",\"data\":{}}";
        var payload = new JsonObject { ["uuid"] = "unknown", ["attempts"] = 9, ["retryUntil"] = 77, ["data"] = new JsonObject { ["command"] = body } }.ToJsonString();
        var failures = new Provider { Job = new("id", "raw", "mail", payload, "failure", DateTimeOffset.UnixEpoch) };
        new FailedJobRetrier(failures, _ => queue, codec: codec).Retry(new FailedJobRetryOptions { Ids = ["id"] });
        var retried = JsonNode.Parse(Assert.Single(queue.Payloads))!;
        Assert.Equal(body, retried["data"]!["command"]!.GetValue<string>()); Assert.Equal(77, retried["retryUntil"]!.GetValue<int>()); Assert.Equal(new[] { "id" }, failures.Forgotten);
        failures.Forgotten.Clear(); failures.Job = failures.Job with { Payload = payload.Replace("laraveldotnet-command-v1", "invalid", StringComparison.Ordinal) };
        Assert.Throws<InvalidOperationException>(() => new FailedJobRetrier(failures, _ => queue, codec: codec).Retry(new FailedJobRetryOptions { Ids = ["id"] }));
        Assert.Empty(failures.Forgotten); Assert.Single(queue.Payloads);
    }

    [Fact]
    public void CancellationAfterAPushAcknowledgesThatJobWithoutResolvingTheNextLazyRow()
    {
        using var cancellation = new CancellationTokenSource(); var yielded = 0; var disposed = false;
        IEnumerable<KeyValuePair<object?, FailedJob>> Rows()
        {
            try { for (var index = 1; index <= 3; index++) { yielded++; yield return new("key-" + index, new(index, "raw", "mail", "{}", "failure", DateTimeOffset.UnixEpoch)); } }
            finally { disposed = true; }
        }
        var failures = new GroupProvider(Rows()); var queue = new CaptureQueue { AfterPush = cancellation.Cancel };
        Assert.Throws<OperationCanceledException>(() => new FailedJobRetrier(failures, _ => queue).Retry(new FailedJobRetryOptions { Ids = ["batch"] }, cancellationToken: cancellation.Token));
        Assert.Equal(1, yielded); Assert.True(disposed); Assert.Equal(new[] { "key-1" }, failures.Forgotten); Assert.Single(queue.Payloads);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MissingModelExceptionsFromDeadlineOrOptionCallbacksAreNotMistakenForRestorationFailures(bool deadline)
    {
        var error = new LaravelDotnet.Database.Eloquent.ModelNotFoundException(typeof(DeadlineJob));
        var codec = new RegisteredQueueCommandCodec().Register<DeadlineJob>("deadline", _ => JsonSerializer.SerializeToElement(new { }), _ => new DeadlineJob(error, deadline));
        var payload = new JsonObject { ["data"] = new JsonObject { ["command"] = codec.Capture(new DeadlineJob(error, deadline)).Body } }.ToJsonString();
        var failures = new Provider { Job = new("id", "raw", "mail", payload, "failure", DateTimeOffset.UnixEpoch) }; var queue = new ThrowingOptionsQueue(error);
        Assert.Same(error, Assert.Throws<LaravelDotnet.Database.Eloquent.ModelNotFoundException>(() => new FailedJobRetrier(failures, _ => queue, codec: codec).Retry(new FailedJobRetryOptions { Ids = ["id"] })));
        Assert.Empty(failures.Forgotten); Assert.Empty(queue.Payloads);
    }

    private static RegisteredQueueCommandCodec Codec() => new RegisteredQueueCommandCodec().RegisterJson<RetryJob>("retry-job-v1");
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = DateTimeOffset.Parse("2026-01-01T00:00:00+00:00", global::System.Globalization.CultureInfo.InvariantCulture); public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Trace { public List<string> Values { get; } = []; }
    [RetryFor(90)] private sealed class RetryJob : Queueable, IShouldQueue
    {
        public string Value { get; set; } = ""; public bool ShouldBeEncrypted { get; set; }
        public string DeduplicationId(string payload, string queue) => JsonNode.Parse(payload)?["attempts"]?.ToString() ?? "initial";
        public void Handle(Trace trace) => trace.Values.Add(Value);
    }
    private class Provider : IFailedJobProvider
    {
        public FailedJob? Job; public List<object?> Lookups { get; } = []; public List<object?> Forgotten { get; } = [];
        public FailedJob? Find(object? id) { Lookups.Add(id); return Job; }
        public bool Forget(object? id) { Forgotten.Add(id); return true; }
        public IReadOnlyList<object?> Ids(string? queue = null) => Job is null ? [] : [Job.Id];
        public IReadOnlyList<FailedJob> All() => Job is null ? [] : [Job];
        public object? Log(string connection, string queue, string payload, Exception error) => throw new NotSupportedException();
        public void Flush(double? hours = null, string? queue = null) => throw new NotSupportedException();
        public long Prune(DateTimeOffset before) => throw new NotSupportedException();
        public long Count(string? connection = null, string? queue = null) => Job is null ? 0 : 1;
    }
    private sealed class GroupProvider(IEnumerable<KeyValuePair<object?, FailedJob>> rows) : Provider, IFailedJobRetryLookupProvider
    { public FailedJobRetryLookup FindForRetry(object? id) => FailedJobRetryLookup.Many(rows); }
    private class CaptureQueue : IQueue, IRawQueue
    {
        public List<string> Payloads { get; } = []; public Action? AfterPush;
        public object? PushRaw(string payload, string? queue = null, IReadOnlyDictionary<string, object?>? options = null) { Payloads.Add(payload); AfterPush?.Invoke(); return null; }
        public object? Push(object command, string? queue = null) => throw new NotSupportedException();
        public object? Later(object delay, object command, string? queue = null) => throw new NotSupportedException();
        public void Bulk(IReadOnlyList<object> commands, string? queue = null) => throw new NotSupportedException();
    }
    private sealed class DeadlineJob(Exception error, bool fail) { public long RetryUntil() { if (fail) throw error; return 123; } }
    private sealed class ThrowingOptionsQueue(Exception error) : CaptureQueue, IQueueableOptionsProvider
    { public IReadOnlyDictionary<string, object?> GetQueueableOptions(object? command, string? queue, string payload) => throw error; }
}
