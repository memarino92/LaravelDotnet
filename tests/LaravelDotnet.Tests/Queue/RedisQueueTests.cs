using System.Text.Json;
using System.Text.Json.Nodes;
using System.Transactions;
using LaravelDotnet.Encryption;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class RedisQueueTests : IDisposable
{
    private readonly ConnectionMultiplexer connection;
    private readonly string prefix = "port:" + Guid.NewGuid().ToString("N") + ":";
    private readonly Clock clock = new();
    public RedisQueueTests()
    {
        var endpoint = Environment.GetEnvironmentVariable("LARAVELDOTNET_REDIS_ENDPOINT") ?? throw new InvalidOperationException("Run Redis tests through the owned tools/redis-test-runtime.ps1 server harness.");
        connection = ConnectionMultiplexer.Connect(endpoint + ",abortConnect=true,connectTimeout=2000,syncTimeout=5000,asyncTimeout=5000");
    }
    private RedisQueue Queue(int? retryAfter = 60, bool cluster = false, int migrationBatch = -1) => new(connection, new() { Prefix = prefix, RetryAfter = retryAfter, Cluster = cluster, MigrationBatchSize = migrationBatch }, clock: clock);
    private static string Raw(string id, int attempts = 0) => JsonSerializer.Serialize(new { id, attempts, uuid = id, job = "handler", data = new[] { "data" }, createdAt = 1767225600 });

    // Pinned Queue::createPayload appends delay after payload hooks; Job::backoff falls back to it.
    [Fact]
    public void BackoffPoliciesReplayPinnedNativeJobs()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "redis-queue.json")));
        var queue = Queue();
        foreach (var row in fixture.RootElement.GetProperty("backoffPolicies").EnumerateArray())
        {
            var body = row.GetProperty("payload").GetRawText();
            var job = new RedisJob(queue, body, body, "emails", "redis", null);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("backoff").GetRawText()), JsonSerializer.SerializeToNode(job.Backoff)));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SubmissionPayloadDelaySurvivesReservationAndProvidesRetryBackoff(bool command)
    {
        var queue = new RedisQueue(connection, new() { Prefix = prefix, Cluster = false },
            codec: new RegisteredQueueCommandCodec().RegisterJson<Command>("command"), clock: clock);
        object[] delays = [0, 5, clock.Now.AddSeconds(12), TimeSpan.FromSeconds(9)];
        long[] expected = [0, 5, 12, 9];
        for (var index = 0; index < delays.Length; index++)
        {
            var name = "delay-" + index;
            if (command) queue.LaterCommand(delays[index], new Command(), name);
            else queue.Later(delays[index], "handler", null, name);
            var payload = Assert.Single(queue.DelayedJobs(name)).Payload;
            Assert.Equal(expected[index], payload.GetProperty("delay").GetInt64());
        }
        if (command) queue.PushCommand(new Command(), "immediate"); else queue.Push("handler", null, "immediate");
        Assert.Equal(JsonValueKind.Null, Assert.Single(queue.PendingJobs("immediate")).Payload.GetProperty("delay").ValueKind);
        clock.Now = clock.Now.AddSeconds(20);
        for (var index = 0; index < delays.Length; index++)
        {
            var job = Assert.IsType<RedisJob>(queue.Pop("delay-" + index));
            Assert.Equal(expected[index], job.Backoff); job.Delete();
        }
    }

    [Fact]
    public void RawDeliveryPreservesReservedBodyAcrossReleaseRetryAndDelete()
    {
        var queue = Queue(); var raw = Raw("job"); Assert.Equal("job", queue.PushRaw(raw));
        Assert.Equal((1L, 1L, 0L, 0L), (queue.Size(), queue.PendingSize(), queue.DelayedSize(), queue.ReservedSize()));
        var job = Assert.IsType<RedisJob>(queue.Pop()); Assert.Equal(raw, job.RawBody); Assert.Equal(1, job.Attempts); Assert.Equal("job", job.Id);
        Assert.NotEqual(raw, job.ReservedBody); Assert.Equal(1, JsonDocument.Parse(job.ReservedBody).RootElement.GetProperty("attempts").GetInt32());
        Assert.Equal(1, queue.ReservedSize()); job.Release(5); Assert.True(job.IsReleased); Assert.Equal(1, queue.DelayedSize()); Assert.Equal(0, queue.ReservedSize());
        Assert.Null(queue.Pop()); clock.Now = clock.Now.AddSeconds(5); var retried = Assert.IsType<RedisJob>(queue.Pop()); Assert.Equal(2, retried.Attempts);
        retried.Delete(); Assert.True(retried.IsDeleted); Assert.Equal(0, queue.Size());
    }

    [Fact]
    public void ExpiredReservationsMigrateUnlessExpirationIsDisabled()
    {
        var queue = Queue(retryAfter: 2); queue.PushRaw(Raw("expired")); queue.Pop(); clock.Now = clock.Now.AddSeconds(2);
        var retry = Assert.IsType<RedisJob>(queue.Pop()); Assert.Equal(2, retry.Attempts); retry.Delete();
        var persistent = Queue(retryAfter: null); persistent.PushRaw(Raw("persistent")); persistent.Pop(); clock.Now = clock.Now.AddYears(1);
        Assert.Null(persistent.Pop()); Assert.Equal(1, persistent.ReservedSize());
    }

    [Fact]
    public void DelayedMigrationRespectsBatchBoundariesAndCreatesOneNotificationPerJob()
    {
        var queue = Queue(migrationBatch: 100); for (var index = 0; index < 205; index++) queue.LaterRaw(-1, Raw(index.ToString()));
        Assert.Equal(205, queue.DelayedSize()); Assert.NotNull(queue.Pop());
        Assert.Equal(105, queue.DelayedSize()); Assert.Equal(99, queue.PendingSize());
        Assert.Equal(99, connection.GetDatabase().ListLength(queue.GetQueueRedisKey() + ":notify"));
        Assert.NotNull(queue.Pop()); Assert.Equal(5, queue.DelayedSize()); Assert.Equal(198, queue.PendingSize());
    }

    [Fact]
    public void InspectionEnumerationAndClearIncludeAllStatesWithPrefixAndClusterKeys()
    {
        var queue = Queue(cluster: true); queue.PushRaw(Raw("first"), "emails"); queue.PushRaw(Raw("second"), "emails"); queue.Pop("emails"); queue.LaterRaw(20, Raw("delayed"), "emails"); queue.PushRaw(Raw("other"), "other");
        Assert.Equal(new[] { "emails", "other" }, queue.AllQueueNames().OrderBy(value => value));
        Assert.Equal(4, queue.TotalSize()); Assert.Equal(2, queue.TotalPendingSize()); Assert.Equal(1, queue.TotalDelayedSize()); Assert.Equal(1, queue.TotalReservedSize());
        Assert.Single(queue.PendingJobs("emails")); Assert.Single(queue.DelayedJobs("emails")); Assert.Single(queue.ReservedJobs("emails"));
        Assert.Equal(1767225600, queue.CreationTimeOfOldestPendingJob("emails")); Assert.Equal(2, queue.AllPendingJobs().Count);
        Assert.Equal(3, queue.Clear("emails")); Assert.Equal(1, queue.TotalSize()); Assert.False(connection.GetDatabase().KeyExists(queue.GetQueueRedisKey("emails") + ":notify"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DurableBulkSubmissionDelaysAndWorkerDelivery(bool cluster)
    {
        using var services = new ServiceCollection().AddSingleton<TimeProvider>(clock).AddScoped<Trace>()
            .AddLaravelRedisQueue(_ => connection, _ => new RegisteredQueueCommandCodec().RegisterJson<Command>("command"), configuration: new() { Prefix = prefix, Cluster = cluster }).BuildServiceProvider();
        using var scope = services.CreateScope(); var provider = scope.ServiceProvider; var queue = (RedisQueue)provider.GetRequiredService<QueueManager>().Connection();
        var queued = 0; provider.GetRequiredService<EventDispatcher>().Listen<JobQueued>(_ => queued++);
        queue.BulkCommands(Enumerable.Range(0, 1105).Select(value => (object)new Command { Value = value }).ToArray());
        Assert.Equal(1105, queue.PendingSize()); Assert.Equal(1105, connection.GetDatabase().ListLength(queue.GetQueueRedisKey() + ":notify")); Assert.Equal(1105, queued);
        var worker = provider.GetRequiredService<Worker>(); await worker.ProcessAsync("redis", queue.Pop()!); Assert.Equal(new[] { 0 }, provider.GetRequiredService<Trace>().Values);
        Assert.Equal(1104, queue.PendingSize()); Assert.Equal(0, queue.ReservedSize());
        queue.LaterCommand(TimeSpan.FromSeconds(60), new Command { Value = 2000 }, "later"); Assert.Equal(1, queue.DelayedSize("later"));
        Assert.Equal(1, queue.Clear("later")); Assert.True(connection.IsConnected);
    }

    [Fact]
    public async Task BlockingNotificationsWakeWithoutBlockingSharedClientAndCancellationClosesWaiter()
    {
        var endpoint = Environment.GetEnvironmentVariable("LARAVELDOTNET_REDIS_ENDPOINT")!;
        var queue = new RedisQueue(connection, new()
        {
            Prefix = prefix, BlockFor = 0, Cluster = false,
            BlockingConnectionFactory = async () => await ConnectionMultiplexer.ConnectAsync(endpoint + ",abortConnect=true,connectTimeout=2000,asyncTimeout=2147483647,syncTimeout=2147483647")
        }, clock: clock);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var waiting = queue.PopAsync(cancellationToken: cancellation.Token);
        try { await Task.Delay(150, cancellation.Token); queue.PushRaw(Raw("wake")); var job = await waiting.WaitAsync(TimeSpan.FromSeconds(5)); Assert.Equal("wake", job!.Id); job.Delete(); }
        finally { cancellation.Cancel(); try { await waiting; } catch (OperationCanceledException) { } }
        using var cancelled = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queue.PopAsync(cancellationToken: cancelled.Token).WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(connection.IsConnected); Assert.Equal(0, queue.Size());
    }

    public sealed class Trace { public List<int> Values { get; } = []; }
    [Fact]
    public void NullableObjectAndFalseLikeScalarSelectorsUseTheDefaultQueue()
    {
        var queue = Queue(); queue.PushRaw(Raw("selector"), (object?)null);
        foreach (var selector in new object?[] { null, 0, false }) { Assert.Equal("queues:default", queue.GetQueue(selector)); Assert.Equal(1, queue.PendingSize(selector)); }
        var job = Assert.IsType<RedisJob>(queue.Pop((object?)null)); job.Delete(); Assert.Equal(0, queue.Size((object?)null));
    }
    [Fact]
    public void NativeOldestJobPoliciesHandleMalformedAndScalarRawBodies()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "redis-queue-integration.json"))); var queue = Queue();
        foreach (var row in json.RootElement.GetProperty("oldest").EnumerateArray())
        {
            queue.Clear(); queue.PushRaw(row.GetProperty("payload").GetString()!);
            Assert.Equal(row.GetProperty("oldest").ValueKind == JsonValueKind.Null ? null : (long?)row.GetProperty("oldest").GetInt64(), queue.CreationTimeOfOldestPendingJob());
        }
    }
    [Fact]
    public void ExplicitNullDataForwardingAndOptionSnapshotsPreserveSubmissionIdentity()
    {
        using var services = new ServiceCollection().AddSingleton(new QueueRoutes().Forward("source", "0")).BuildServiceProvider();
        var settings = new RedisQueueOptions { Prefix = prefix, Cluster = false, DefaultQueue = "primary" };
        var queue = new RedisQueue(connection, settings, services: services, clock: clock);
        settings.Prefix = "changed:"; settings.DefaultQueue = "changed";
        Assert.Equal("queues:primary", queue.GetQueue()); Assert.Equal(prefix + "queues:0", queue.GetQueueRedisKey("source"));
        queue.Push("handler", null, "source"); var inspected = Assert.Single(queue.PendingJobs("source"));
        Assert.Equal("source", inspected.Queue); Assert.Equal(JsonValueKind.Null, inspected.Payload.GetProperty("data").ValueKind);
        var job = Assert.IsType<RedisJob>(queue.Pop("source")); Assert.Equal("source", job.Queue); job.Delete(); Assert.Equal(0, queue.Size("source"));
    }
    public static IEnumerable<object[]> NativeBulkCounts()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "redis-queue-integration.json")));
        return json.RootElement.GetProperty("cases").EnumerateArray().Where(row => row.GetProperty("source").GetString() == "testBulkPushScriptCreatesOneNotificationPerJob")
            .Select(row => new object[] { row.GetProperty("arguments")[0].GetInt32(), row.GetProperty("assertions")[0][1].EnumerateArray().Select(value => value.GetString()!).ToArray() }).ToArray();
    }
    [Theory, MemberData(nameof(NativeBulkCounts))]
    public void OriginalBulkNotificationVectorsUseExactNativeScript(int count, string[] expected)
    {
        var queue = Queue(cluster: true); var key = queue.GetQueueRedisKey("bulk");
        connection.GetDatabase().ScriptEvaluate(RedisQueueLua.BulkPush, [key, key + ":notify"], expected.Select(value => (RedisValue)value).ToArray());
        Assert.Equal(expected, connection.GetDatabase().ListRange(key).Select(value => value.ToString()));
        Assert.Equal(Enumerable.Repeat("1", count), connection.GetDatabase().ListRange(key + ":notify").Select(value => value.ToString()));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeferredBulkUsesCapturedPayloadAndDiscardsRollback(bool cluster)
    {
        using var services = new ServiceCollection().AddSingleton<TimeProvider>(clock).AddScoped<Trace>().AddLaravelRedisQueue(_ => connection,
            _ => new RegisteredQueueCommandCodec().RegisterJson<Command>("command"), configuration: new() { Prefix = prefix, Cluster = cluster, AfterCommit = true }).BuildServiceProvider();
        using var scope = services.CreateScope(); var provider = scope.ServiceProvider; var queue = (RedisQueue)provider.GetRequiredService<QueueManager>().Connection(); var events = 0;
        provider.GetRequiredService<EventDispatcher>().Listen<JobQueued>(_ => events++);
        var command = new Command { Value = 40 };
        using (var transaction = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
        {
            queue.BulkCommands([command]); command.Value = 99; Assert.Equal(0, queue.Size()); Assert.Equal(0, events); transaction.Complete();
        }
        await provider.GetRequiredService<QueueTransactions>().Completion; Assert.Equal(1, events);
        await provider.GetRequiredService<Worker>().ProcessAsync("redis", queue.Pop()!); Assert.Equal(new[] { 40 }, provider.GetRequiredService<Trace>().Values);
        using (new TransactionScope(TransactionScopeAsyncFlowOption.Enabled)) { queue.PushCommand(new Command()); Assert.Equal(0, queue.Size()); }
        await provider.GetRequiredService<QueueTransactions>().Completion; Assert.Equal(0, queue.Size()); Assert.Equal(1, events);
    }
    [Fact]
    public async Task EncryptedCommandsRestoreInFreshScopeAndDoNotTransferConnectionOwnership()
    {
        var encryption = new Encrypter(Encrypter.GenerateKey("aes-256-gcm"), "aes-256-gcm");
        using var services = new ServiceCollection().AddSingleton<TimeProvider>(clock).AddScoped<Trace>().AddLaravelEncryption(encryption)
            .AddLaravelRedisQueue(_ => connection, _ => new RegisteredQueueCommandCodec().RegisterJson<EncryptedCommand>("encrypted"), configuration: new() { Prefix = prefix, Cluster = false }).BuildServiceProvider(validateScopes: true);
        using (var producer = services.CreateScope())
        {
            var writer = (RedisQueue)producer.ServiceProvider.GetRequiredService<QueueManager>().Connection(); writer.PushCommand(new EncryptedCommand { Value = 70001 });
            var payload = Assert.Single(writer.PendingJobs()).Payload; Assert.True(payload.GetProperty("data").GetProperty("commandEncrypted").GetBoolean());
            Assert.DoesNotContain("70001", payload.GetRawText());
        }
        Assert.True(connection.IsConnected);
        using var consumer = services.CreateScope(); var provider = consumer.ServiceProvider; var queue = (RedisQueue)provider.GetRequiredService<QueueManager>().Connection();
        await provider.GetRequiredService<Worker>().ProcessAsync("redis", queue.Pop()!); Assert.Equal(new[] { 70001 }, provider.GetRequiredService<Trace>().Values); Assert.Equal(0, queue.Size());
    }
    public sealed class EncryptedCommand : IShouldQueue, IShouldBeEncrypted { public int Value { get; set; } public void Handle(Trace trace) => trace.Values.Add(Value); }
    public static IEnumerable<object[]> NativeJobs()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "redis-queue.json")));
        return json.RootElement.GetProperty("cases").EnumerateArray().Where(row => row.GetProperty("operations").GetArrayLength() == 0).Select(row => new object[] { new RedisQueueReferenceTests.NativeCase(row.Clone()) }).ToArray();
    }
    private static object Snapshot(RedisJob job) => new { raw = job.RawBody, reserved = job.ReservedBody, attempts = job.Attempts, id = job.Id.Length == 0 ? null : job.Id, queue = job.Queue, connection = job.ConnectionName, deleted = job.IsDeleted, released = job.IsReleased };
    [Theory, MemberData(nameof(NativeJobs))]
    public async Task OriginalJobMethodsReplayAgainstRealReservedStorage(RedisQueueReferenceTests.NativeCase reference)
    {
        var fixture = reference.Fixture; var fire = reference.ToString() == "testFireProperlyCallsTheJobHandler";
        var expected = fire ? fixture.GetProperty("assertions")[0][1][0][0] : fixture.GetProperty("calls")[0].GetProperty("arguments")[1];
        var queue = Queue(); var job = new RedisJob(queue, expected.GetProperty("raw").GetString()!, expected.GetProperty("reserved").GetString()!, "default", "connection-name", null);
        connection.GetDatabase().SortedSetAdd(queue.GetQueueRedisKey() + ":reserved", job.ReservedBody, 1767225660);
        if (fire)
        {
            using var services = new ServiceCollection().AddLaravelQueues().AddSingleton<NamedHandler>().BuildServiceProvider();
            services.GetRequiredService<QueueHandlerRegistry>().Register<NamedHandler>("foo");
            await job.FireAsync(services); var call = Assert.Single(services.GetRequiredService<NamedHandler>().Calls);
            Assert.Same(job, call.Job); Assert.Equal(new object?[] { "data" }, Assert.IsType<object?[]>(call.Data));
        }
        else if (reference.ToString() == "testDeleteRemovesTheJobFromRedis") { job.Delete(); Assert.Equal(0, queue.ReservedSize()); }
        else { job.Release(1); Assert.Equal(0, queue.ReservedSize()); Assert.Equal(1, queue.DelayedSize()); Assert.Equal(1767225601d, connection.GetDatabase().SortedSetScore(queue.GetQueueRedisKey() + ":delayed", job.ReservedBody)); }
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(Snapshot(job))));
    }
    [Fact]
    public void NativeJobMetadataPoliciesPreserveAttemptsAndBodies()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "redis-queue.json")));
        foreach (var row in json.RootElement.GetProperty("jobs").EnumerateArray())
        {
            var expected = row.GetProperty("job"); var job = new RedisJob(Queue(), expected.GetProperty("raw").GetString()!, expected.GetProperty("reserved").GetString()!, "emails", "redis", null);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(Snapshot(job))));
        }
    }
    [Fact]
    public async Task SecondaryQueueSuccessAvoidsPrimaryBlockingAndSharedConnectionIsNeverDisposed()
    {
        var queue = new RedisQueue(connection, new() { Prefix = prefix, Cluster = false, BlockFor = 0, BlockingConnectionFactory = () => Task.FromResult<IConnectionMultiplexer>(connection) }, clock: clock);
        queue.PushRaw(Raw("secondary"), "low"); Assert.NotNull(await queue.PopAsync("low", 1)); Assert.Null(await queue.PopAsync("high", 0));
        await Assert.ThrowsAsync<InvalidOperationException>(() => queue.PopAsync("high")); Assert.True(connection.IsConnected);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BulkPayloadRetainsEachCommandsDelay(bool cluster)
    {
        var queue = new RedisQueue(connection, new() { Prefix = prefix, Cluster = cluster },
            codec: new RegisteredQueueCommandCodec().RegisterJson<DelayedCommand>("delayed"), clock: clock);
        queue.BulkCommands([new DelayedCommand(), new DelayedCommand().WithDelay(6)]);
        Assert.Equal(JsonValueKind.Null, Assert.Single(queue.PendingJobs()).Payload.GetProperty("delay").ValueKind);
        Assert.Equal(6, Assert.Single(queue.DelayedJobs()).Payload.GetProperty("delay").GetInt64());
    }
    public sealed class DelayedCommand : Queueable, IShouldQueue { public void Handle() { } }
    public sealed class NamedHandler { public List<(QueueJob Job, object? Data)> Calls { get; } = []; public void Fire(QueueJob job, object? data) => Calls.Add((job, data)); }
    public sealed class Command : IShouldQueue { public int Value { get; set; } public void Handle(Trace trace) => trace.Values.Add(Value); }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1767225600); public override DateTimeOffset GetUtcNow() => Now; }
    public void Dispose()
    {
        try { foreach (var server in connection.GetServers()) foreach (var key in server.Keys(pattern: prefix + "*")) connection.GetDatabase().KeyDelete(key); }
        finally { connection.Dispose(); }
    }
}
