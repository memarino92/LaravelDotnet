using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using StackExchange.Redis;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class RedisQueueIntegrationReferenceTests : IDisposable
{
    public sealed record NativeCase(JsonElement Fixture) { public override string ToString() => Fixture.GetProperty("source").GetString() + ":" + Fixture.GetProperty("vector"); }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "redis-queue-integration.json")));
        return document.RootElement.GetProperty("cases").EnumerateArray().Select(row => new object[] { new NativeCase(row.Clone()) }).ToArray();
    }
    private const string NativeCommand = "Illuminate\\Tests\\Integration\\Queue\\RedisQueueIntegrationTestJob";
    private readonly ConnectionMultiplexer connection;
    private readonly string prefix = "replay:" + Guid.NewGuid().ToString("N") + ":";
    public RedisQueueIntegrationReferenceTests()
    {
        var endpoint = Environment.GetEnvironmentVariable("LARAVELDOTNET_REDIS_ENDPOINT") ?? throw new InvalidOperationException("Use tools/test-redis-queue.ps1.");
        connection = ConnectionMultiplexer.Connect(endpoint + ",abortConnect=true,connectTimeout=2000,syncTimeout=5000");
    }

    [Theory, MemberData(nameof(Cases))]
    public void OriginalIntegrationAssertionsReplay(NativeCase reference)
    {
        var name = reference.Fixture.GetProperty("source").GetString()!; var observed = new List<object?[]>(); var events = new EventDispatcher();
        var noExpiry = name is "testNotExpireJobsWhenExpireNull" or "testPopPopsDelayedJobOffOfRedisWhenExpireNull";
        var retry = noExpiry ? (int?)null : name == "testExpireJobsWhenExpireSet" ? 30 : 60;
        var codec = new RegisteredQueueCommandCodec().RegisterJson<Command>("command").RegisterJson<DelayedCommand>("delayed");
        var blocking = name.StartsWith("testBlockingPop", StringComparison.Ordinal);
        var queue = new RedisQueue(connection, new() { Prefix = prefix, Cluster = false, RetryAfter = retry, BlockFor = blocking ? 5 : null,
            BlockingConnectionFactory = async () => await ConnectionMultiplexer.ConnectAsync(Environment.GetEnvironmentVariable("LARAVELDOTNET_REDIS_ENDPOINT") + ",abortConnect=true,connectTimeout=2000,asyncTimeout=10000") }, codec, clock: new Clock(), events: events);
        var database = connection.GetDatabase(); var key = queue.GetQueueRedisKey(); const long now = 1767225600;
        void Emit(string kind, params object?[] values) => observed.Add([kind, .. values.Select(Normalize)]);
        void Eq(object? value) => Emit("equals", value);
        void Same(object? value) => Emit("same", value);
        void Null(object? value) { Assert.Null(value); Emit("null"); }
        void NotNull(object? value) { Assert.NotNull(value); Emit("notNull"); }
        void Instance(object? value)
        {
            Emit("instance", value switch { RedisJob => "RedisJob", InspectedJob => "InspectedJob", DateTimeOffset => "Carbon", Command => "RedisQueueIntegrationTestJob", JobQueueing => "JobQueueing", JobQueued => "JobQueued", _ => throw new InvalidOperationException("Unexpected native type projection.") });
        }
        void Less(long expected, double actual) { Assert.True(actual <= expected); Emit("lessOrEqual", expected, (long)actual); }
        void Greater(long expected, double actual) { Assert.True(actual >= expected); Emit("greaterOrEqual", expected, (long)actual); }
        Command Decode(string payload) { using var json = JsonDocument.Parse(payload); return (Command)codec.Decode(json.RootElement.GetProperty("data").GetProperty("command").GetString()!).Restore(); }
        void PopValue() => Eq(Decode(Assert.IsType<RedisJob>(queue.Pop()).RawBody));
        SortedSetEntry Reserved() => Assert.Single(database.SortedSetRangeByRankWithScores(key + ":reserved"));
        switch (name)
        {
            case "testExpiredJobsArePopped":
                queue.LaterCommand(1000, new Command { I = 0 }); queue.LaterCommand(-200, new Command { I = 1 }); queue.LaterCommand(-300, new Command { I = 2 }); queue.LaterCommand(-100, new Command { I = 3 });
                PopValue(); PopValue(); PopValue(); Null(queue.Pop()); Eq(queue.DelayedSize()); Eq(queue.ReservedSize()); break;
            case "testPopProperlyPopsJobOffOfRedis":
                queue.PushCommand(new Command { I = 10 }); var popped = Assert.IsType<RedisJob>(queue.Pop());
                Eq(Decode(popped.RawBody)); Eq(popped.Attempts); Eq(Decode(popped.ReservedBody));
                using (var payload = JsonDocument.Parse(popped.ReservedBody)) { Eq(payload.RootElement.GetProperty("attempts").GetInt32()); Assert.Equal(popped.Id, payload.RootElement.GetProperty("id").GetString()); Eq(popped.Id); }
                Eq(queue.ReservedSize()); var reserved = Reserved(); Less(now + 60, reserved.Score); Greater(now + 60, reserved.Score); Eq(Decode(reserved.Element.ToString())); break;
            case "testPopProperlyPopsDelayedJobOffOfRedis":
            case "testPopPopsDelayedJobOffOfRedisWhenExpireNull":
            case "testExpireJobsWhenExpireSet":
                if (name == "testExpireJobsWhenExpireSet") queue.PushCommand(new Command { I = 10 }); else queue.LaterCommand(-10, new Command { I = 10 });
                PopValue(); Eq(queue.ReservedSize()); var single = Reserved(); Less(now + (retry ?? 0), single.Score); Greater(now + (retry ?? 0), single.Score); Eq(Decode(single.Element.ToString())); break;
            case "testBlockingPopProperlyPopsJobOffOfRedis":
                queue.PushCommand(new Command { I = 10 }); var ready = queue.Pop(); NotNull(ready); Eq(Decode(ready!.ReservedBody)); break;
            case "testBlockingPopProperlyPopsExpiredJobs":
                queue.UuidFactory = () => "uuid"; queue.LaterCommand(-200, new Command { I = 0 }); queue.LaterCommand(-200, new Command { I = 1 });
                PopValue(); PopValue(); Eq(database.ListLength(key + ":notify")); Eq(queue.DelayedSize()); Eq(queue.ReservedSize()); break;
            case "testNotExpireJobsWhenExpireNull":
                queue.PushCommand(new Command { I = -20 }); queue.Pop(); queue.PushCommand(new Command { I = 10 }); PopValue(); Eq(queue.ReservedSize());
                var members = database.SortedSetRangeByRankWithScores(key + ":reserved").Select(entry => (Job: Decode(entry.Element.ToString()), entry.Score)).OrderBy(entry => entry.Job.I);
                foreach (var member in members) { Instance(member.Job); Assert.Contains(member.Job.I, new[] { 10, -20 }); Emit("contains", member.Job.I); Less(now, member.Score); Greater(now, member.Score); } break;
            case "testRelease":
                queue.PushCommand(new Command { I = 30 }); queue.Pop()!.Release(1000); Eq(queue.DelayedSize()); var delayed = Assert.Single(database.SortedSetRangeByRankWithScores(key + ":delayed"));
                Greater(now + 1000, delayed.Score); Less(now + 1000, delayed.Score);
                using (var payload = JsonDocument.Parse(delayed.Element.ToString())) Eq(payload.RootElement.GetProperty("attempts").GetInt32()); Eq(Decode(delayed.Element.ToString())); Null(queue.Pop()); break;
            case "testReleaseInThePast": queue.PushCommand(new Command { I = 30 }); queue.Pop()!.Release(-3); Instance(queue.Pop()); break;
            case "testDelete": queue.PushCommand(new Command { I = 30 }); queue.Pop()!.Delete(); Eq(queue.DelayedSize()); Eq(queue.ReservedSize()); Eq(queue.PendingSize()); Null(queue.Pop()); break;
            case "testClear": queue.PushCommand(new Command { I = 30 }); queue.PushCommand(new Command { I = 40 }); Eq(queue.Clear()); Eq(queue.Size()); Eq(database.ListLength(key + ":notify")); break;
            case "testSize":
                Eq(queue.Size()); queue.PushCommand(new Command { I = 1 }); Eq(queue.Size()); queue.LaterCommand(60, new Command { I = 2 }); Eq(queue.Size()); queue.PushCommand(new Command { I = 3 }); Eq(queue.Size());
                var held = queue.Pop()!; Eq(queue.Size()); held.Delete(); Eq(queue.Size()); break;
            case "testPushJobQueueingAndJobQueuedEvents":
                var dispatched = new List<object>(); events.Listen<JobQueueing>(value => dispatched.Add(value)); events.Listen<JobQueued>(value => dispatched.Add(value));
                var command = new Command { I = 5 }; queue.PushCommand(command); Emit("count", dispatched.Count); Instance(dispatched[0]); Assert.Same(command, ((JobQueueing)dispatched[0]).Job); Same(((JobQueueing)dispatched[0]).Job);
                Instance(dispatched[1]); Assert.Same(command, ((JobQueued)dispatched[1]).Job); Same(((JobQueued)dispatched[1]).Job); Assert.IsType<string>(((JobQueued)dispatched[1]).Id); Emit("string"); break;
            case "testBulkJobQueuedEvent":
                var queueing = 0; var queued = 0; events.Listen<JobQueueing>(_ => queueing++); events.Listen<JobQueued>(_ => queued++);
                queue.BulkCommands([new Command { I = 5 }, new Command { I = 10 }, new Command { I = 15 }]); Assert.Equal(3, queueing); Assert.Equal(3, queued); break;
            case "testDelayedJobsWorkWithPhpRedisSerializationEnabled":
                queue.LaterCommand(-10, new Command { I = 42 }); var serialized = queue.Pop(); NotNull(serialized);
                using (var json = JsonDocument.Parse(serialized!.RawBody)) { NotNull(json.RootElement); Assert.True(json.RootElement.TryGetProperty("data", out _)); Emit("property", "data"); }
                var decoded = Decode(serialized.RawBody); Eq(decoded); Eq(decoded.I); break;
            case "testPendingJobs": case "testDelayedJobs": case "testReservedJobs":
            case "testAllPendingJobs": case "testAllDelayedJobs": case "testAllReservedJobs":
                var all = name.StartsWith("testAll", StringComparison.Ordinal); var state = name.Contains("Delayed", StringComparison.Ordinal) ? "delayed" : name.Contains("Reserved", StringComparison.Ordinal) ? "reserved" : "pending";
                if (state == "delayed") { queue.LaterCommand(60, new Command { I = all ? 1 : 99 }); if (all) queue.LaterCommand(60, new Command { I = 2 }, "emails"); }
                else { queue.PushCommand(new Command { I = all ? 1 : 99 }); if (all) queue.PushCommand(new Command { I = 2 }, "emails"); if (state == "reserved") { queue.Pop(); if (all) queue.Pop("emails"); } }
                var jobs = (state, all) switch { ("delayed", true) => queue.AllDelayedJobs(), ("reserved", true) => queue.AllReservedJobs(), ("pending", true) => queue.AllPendingJobs(), ("delayed", false) => queue.DelayedJobs(), ("reserved", false) => queue.ReservedJobs(), _ => queue.PendingJobs() };
                Emit("count", jobs.Count); var inspected = jobs[0]; Instance(inspected); Same(inspected.Name); Same(inspected.Attempts); NotNull(inspected.Uuid); Instance(inspected.CreatedAt);
                if (all) Same(jobs.Select(job => job.Queue).OrderBy(value => value, StringComparer.Ordinal).ToArray()); else Same(inspected.Queue); break;
            case "testTotalSize": case "testTotalPendingSize": case "testTotalDelayedSize": case "testTotalReservedSize":
                if (name == "testTotalDelayedSize") { queue.LaterCommand(60, new Command { I = 1 }); queue.LaterCommand(60, new Command { I = 2 }, "emails"); }
                else { queue.PushCommand(new Command { I = 1 }); queue.PushCommand(new Command { I = 2 }, "emails"); if (name == "testTotalReservedSize") { queue.Pop(); queue.Pop("emails"); } else if (name == "testTotalSize") queue.LaterCommand(60, new Command { I = 3 }); }
                Same(name switch { "testTotalSize" => queue.TotalSize(), "testTotalPendingSize" => queue.TotalPendingSize(), "testTotalDelayedSize" => queue.TotalDelayedSize(), _ => queue.TotalReservedSize() }); break;
            case "testBulkPushesAllJobsOntoQueue":
                queue.BulkCommands([new Command { I = 1 }, new Command { I = 2 }, new Command { I = 3 }], "bulk-test"); Same(queue.Size("bulk-test"));
                Same(Enumerable.Range(0, 3).Select(_ => Decode(queue.Pop("bulk-test")!.RawBody).I).OrderBy(value => value).ToArray()); Null(queue.Pop("bulk-test")); break;
            case "testPayloadHooksAreAppliedToTheQueuedPayload":
                string? receivedQueue = null;
                SyncQueue.CreatePayloadUsing((_, selected, _) => { receivedQueue = selected; return new Dictionary<string, object?> { ["custom"] = "taylor" }; });
                SyncQueue.CreatePayloadUsing((_, _, _) => new Dictionary<string, object?> { ["bar"] = "foo" });
                try { queue.Push("foo", new[] { "data" }); } finally { SyncQueue.CreatePayloadUsing(null); }
                using (var payload = JsonDocument.Parse(queue.Pop()!.RawBody)) { Same(payload.RootElement.GetProperty("job").GetString()); Same(payload.RootElement.GetProperty("data").EnumerateArray().Select(value => value.GetString()).ToArray()); Same(payload.RootElement.GetProperty("custom").GetString()); Same(payload.RootElement.GetProperty("bar").GetString()); } Same(receivedQueue); break;
            case "testLaterAcceptsADateTimeDelay":
                queue.LaterCommand(DateTimeOffset.FromUnixTimeSeconds(now - 100), new Command { I = 1 }); queue.LaterCommand(DateTimeOffset.FromUnixTimeSeconds(now + 1000), new Command { I = 2 }); PopValue(); Null(queue.Pop()); Eq(queue.DelayedSize()); break;
            case "testQueueNamesCanBeEnums":
                queue.PushCommand(new Command { I = 1 }, "emails"); queue.PushCommand(new Command { I = 2 }, "emails"); queue.PushCommand(new Command { I = 3 }, "other");
                Same(queue.Size(QueueName.Emails)); Same(queue.PendingJobs(QueueName.Emails).Count); Same(queue.PendingJobs(QueueName.Emails)[0].Queue); break;
            case "testBulkPushesDelayedJobsOntoDelayedQueue":
                queue.BulkCommands([new Command { I = 1 }, new DelayedCommand { I = 2 }], "bulk-delay"); Same(queue.PendingSize("bulk-delay")); Same(queue.DelayedSize("bulk-delay")); break;
            case "testBulkPushesManyJobsOntoQueue":
                queue.BulkCommands(Enumerable.Range(0, 1050).Select(value => (object)new Command { I = value }).ToArray(), "bulk-many"); Same(queue.Size("bulk-many")); Same(database.ListLength(queue.GetQueueRedisKey("bulk-many") + ":notify")); break;
            case "testBulkPushScriptCreatesOneNotificationPerJob":
                var count = reference.Fixture.GetProperty("arguments")[0].GetInt32(); var payloads = Enumerable.Range(0, count).Select(value => "job-" + value.ToString(CultureInfo.InvariantCulture)).ToArray();
                database.ScriptEvaluate(RedisQueueLua.BulkPush, [key, key + ":notify"], payloads.Select(value => (RedisValue)value).ToArray()); Same(database.ListRange(key).Select(value => value.ToString()).ToArray()); Same(database.ListRange(key + ":notify").Select(value => value.ToString()).ToArray()); break;
            case "testAllQueueNamesReturnsQueuesAcrossMultipleQueues": queue.PushCommand(new Command { I = 1 }); queue.PushCommand(new Command { I = 2 }, "emails"); queue.PushCommand(new Command { I = 3 }, "notifications"); Same(queue.AllQueueNames().OrderBy(value => value, StringComparer.Ordinal).ToArray()); break;
            default: throw new InvalidOperationException("An original integration method has no CLR counterpart: " + name);
        }
        var expected = JsonNode.Parse(reference.Fixture.GetProperty("assertions").GetRawText()); var actual = JsonSerializer.SerializeToNode(observed);
        // Native inequality assertions accept Predis numeric score strings and PhpRedis numbers alike.
        foreach (var assertion in expected!.AsArray())
            if (assertion![0]!.GetValue<string>() is "lessOrEqual" or "greaterOrEqual")
                for (var index = 1; index < assertion.AsArray().Count; index++)
                    if (assertion[index] is JsonValue value && value.TryGetValue<string>(out var text) && long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)) assertion[index] = JsonValue.Create(number);
        Assert.True(JsonNode.DeepEquals(expected, actual), $"Native assertions differ for {reference}: expected {expected}, actual {actual}");
    }

    private static object? Normalize(object? value) => value switch
    {
        Command command => new Dictionary<string, object?> { ["class"] = NativeCommand, ["properties"] = new { i = command.I } },
        string text when text == typeof(Command).FullName => NativeCommand,
        string text when text.Length == 32 && text.All(char.IsAsciiLetterOrDigit) => "<generated-id>",
        _ => value
    };
    public class Command : IShouldQueue { public int I { get; set; } }
    [Delay(60)] public sealed class DelayedCommand : Command { }
    private enum QueueName { [JsonStringEnumMemberName("emails")] Emails }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeSeconds(1767225600); }
    public void Dispose() { try { foreach (var server in connection.GetServers()) foreach (var key in server.Keys(pattern: prefix + "*")) connection.GetDatabase().KeyDelete(key); } finally { connection.Dispose(); } }
}
