using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class BeanstalkdQueueReferenceTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = Fixture();
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "beanstalkd-queue.json")));
    [Theory, MemberData(nameof(Cases))]
    public async Task OriginalQueueAndJobContractsReplay(string source, string expected)
    {
        using var row = JsonDocument.Parse(expected); var client = new ReplayClient(row.RootElement.GetProperty("calls"), source.Contains("DelayAttribute", StringComparison.Ordinal));
        var handler = new Handler(); var events = new EventDispatcher(); var failures = new List<JobFailed>(); events.Listen<JobFailed>(failures.Add);
        using var services = new ServiceCollection().AddSingleton(handler).AddSingleton(new QueueHandlerRegistry().Register<Handler>("foo")).BuildServiceProvider();
        var queue = new BeanstalkdQueue(client, new() { BlockFor = source.StartsWith("testBlocking", StringComparison.Ordinal) ? 60 : 0 },
            new RegisteredQueueCommandCodec().RegisterJson<DelayedCommand>("delayed"), services, new Clock(), events)
        { ConnectionName = "connection-name", UuidFactory = () => "00000000-0000-4000-8000-000000000001" };
        Assert.Same(client, queue.GetClient());
        switch (source)
        {
            case "testPushProperlyPushesJobOntoBeanstalkd": queue.Push("foo", new[] { "data" }, "stack"); queue.Push("foo", new[] { "data" }); break;
            case "testDelayedPushProperlyPushesJobOntoBeanstalkd": queue.Later(5, "foo", new[] { "data" }, "stack"); queue.Later(5, "foo", new[] { "data" }); break;
            case "testBulkRespectsDelayAttributeWhenPushingOntoBeanstalkd": queue.BulkCommands([new DelayedCommand()]); break;
            case "testPopProperlyPopsJobOffOfBeanstalkd":
            case "testBlockingPopProperlyPopsJobOffOfBeanstalkd": Assert.IsType<BeanstalkdJob>(queue.Pop()); break;
            case "testDeleteProperlyRemoveJobsOffBeanstalkd": queue.DeleteMessage("default", "1"); break;
            default:
                var body = source == "testFireProperlyCallsTheJobHandler" ? "{\"job\":\"foo\",\"data\":[\"data\"]}" : source == "testFailProperlyCallsTheJobHandler" ? "{\"job\":\"foo\",\"uuid\":\"test-uuid\",\"data\":[\"data\"]}" : "";
                var message = new BeanstalkdMessage("1", body); var job = new BeanstalkdJob(queue, message, "default", "connection-name", events);
                Assert.Same(message, job.GetMessage()); Assert.Same(client, job.GetClient()); Assert.Equal(body, job.RawBody); Assert.Equal("1", job.Id);
                switch (source)
                {
                    case "testFireProperlyCallsTheJobHandler":
                        await job.FireAsync(services); var call = Assert.Single(handler.Fired); Assert.Same(job, call.Job); Assert.Equal("data", Assert.Single(Assert.IsType<object?[]>(call.Data))); break;
                    case "testFailProperlyCallsTheJobHandler":
                        var error = new Exception(); job.Fail(error); var failed = Assert.Single(handler.FailedCalls);
                        Assert.Equal("data", Assert.Single(Assert.IsType<object?[]>(failed.Data))); Assert.Same(error, failed.Error); Assert.Equal("test-uuid", failed.Uuid); Assert.Same(job, failed.Job);
                        var failure = Assert.Single(failures); Assert.Same(job, failure.Job); Assert.Same(error, failure.Exception); Assert.True(job.HasFailed); Assert.True(job.IsDeleted); break;
                    case "testDeleteRemovesTheJobFromBeanstalkd": job.Delete(); Assert.True(job.IsDeleted); break;
                    case "testReleaseProperlyReleasesJobOntoBeanstalkd": job.Release(); Assert.True(job.IsReleased); Assert.False(job.IsDeleted); break;
                    case "testBuryProperlyBuryTheJobFromBeanstalkd": job.Bury(); Assert.True(job.IsReleased); Assert.False(job.IsDeleted); break;
                    default: throw new InvalidOperationException(source);
                }
                break;
        }
        client.Verify();
    }

    [Fact]
    public void NativeStatisticsAndUnsupportedCapabilitiesReplay()
    {
        using var fixture = Fixture(); var policies = fixture.RootElement.GetProperty("policies");
        foreach (var policy in policies.EnumerateArray())
        {
            var client = new ReplayClient(policy.GetProperty("calls")); var queue = new BeanstalkdQueue(client);
            switch (policy.GetProperty("source").GetString())
            {
                case "nativeTubeStatistics": Equal(policy.GetProperty("metrics"), new[] { queue.Size("emails"), queue.PendingSize("emails"), queue.DelayedSize("emails"), queue.ReservedSize("emails") }); break;
                case "nativeUnsupportedInspection":
                    Equal(policy.GetProperty("result"), new
                    {
                        totals = new[] { queue.TotalSize(), queue.TotalPendingSize(), queue.TotalDelayedSize(), queue.TotalReservedSize() },
                        browsing = new[] { queue.PendingJobs(), queue.DelayedJobs(), queue.ReservedJobs(), queue.AllPendingJobs(), queue.AllDelayedJobs(), queue.AllReservedJobs() },
                        oldest = queue.CreationTimeOfOldestPendingJob(), clearable = (object)queue is IClearableQueue
                    }); break;
                case "nativeWatchReplacementAndEmptyReserve": Assert.Null(queue.Pop("emails")); break;
                case "nativeReservationAttempts":
                    var expected = policy.GetProperty("job"); var raw = expected.GetProperty("raw").GetProperty("payload").GetRawText();
                    var job = new BeanstalkdJob(queue, new(expected.GetProperty("id").GetString()!, raw), "emails", "beanstalkd", null);
                    Assert.Equal(policy.GetProperty("attempts").GetInt32(), job.Attempts); Assert.Equal("18446744073709551615", job.Id); break;
                default: throw new InvalidOperationException("Unported native policy: " + policy.GetProperty("source").GetString());
            }
            client.Verify();
        }
    }
    private static void Equal(JsonElement expected, object? actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(actual)), expected.GetRawText() + "\n" + JsonSerializer.Serialize(actual));
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeSeconds(1767225600); }
    [Delay(15)] public sealed class DelayedCommand { }
    public sealed class Handler
    {
        public List<(QueueJob Job, object? Data)> Fired { get; } = [];
        public List<(object? Data, Exception? Error, string? Uuid, QueueJob Job)> FailedCalls { get; } = [];
        public void Fire(QueueJob job, object? data) => Fired.Add((job, data));
        public void Failed(object? data, Exception? error, string? uuid, QueueJob job) => FailedCalls.Add((data, error, uuid, job));
    }
    private sealed class ReplayClient : IBeanstalkdClient
    {
        private readonly Queue<JsonElement> calls;
        private readonly bool bulk;
        public ReplayClient(JsonElement calls, bool bulk = false) { this.calls = new(calls.EnumerateArray().Where(call => call.GetProperty("kind").GetString() != "getId").Select(call => call.Clone())); this.bulk = bulk; }
        private JsonElement Next(string kind, params object?[] arguments)
        {
            var expected = calls.Dequeue(); Assert.Equal(expected.GetProperty("kind").GetString(), kind);
            if (bulk && kind == "put")
            {
                var values = expected.GetProperty("arguments");
                for (var index = 1; index < arguments.Length; index++) Equal(values[index], arguments[index]);
                using var payload = JsonDocument.Parse(Assert.IsType<string>(arguments[0])); Assert.Equal(15, payload.RootElement.GetProperty("delay").GetInt32());
                var codec = new RegisteredQueueCommandCodec().RegisterJson<DelayedCommand>("delayed"); Assert.IsType<DelayedCommand>(codec.Decode(payload.RootElement.GetProperty("data").GetProperty("command").GetString()!).Restore());
            }
            else Equal(expected.GetProperty("arguments"), arguments.Select(Normalize).ToArray());
            return expected.GetProperty("result");
        }
        private static object? Normalize(object? value) => value switch
        {
            BeanstalkdTubeName tube => new { tube = tube.Value },
            BeanstalkdMessage message => new { id = message.Id, body = Normalize(message.Body) },
            string text when text.StartsWith('{') => new { payload = JsonNode.Parse(text) },
            _ => value
        };
        public void Verify() => Assert.Empty(calls);
        public void UseTube(BeanstalkdTubeName tube) => Next("useTube", tube);
        public string Put(string payload, uint priority, long delay, long timeToRun) { Next("put", payload, priority, delay, timeToRun); return "1"; }
        public void Watch(BeanstalkdTubeName tube) => Next("watch", tube);
        public IReadOnlyList<BeanstalkdTubeName> ListTubesWatched() => Next("listTubesWatched").GetProperty("tubes").EnumerateArray().Select(tube => new BeanstalkdTubeName(tube.GetProperty("tube").GetString()!)).ToArray();
        public void Ignore(BeanstalkdTubeName tube) => Next("ignore", tube);
        public ValueTask<BeanstalkdMessage?> ReserveWithTimeoutAsync(int seconds, CancellationToken cancellationToken = default)
        {
            var result = Next("reserveWithTimeout", seconds); return ValueTask.FromResult(result.ValueKind == JsonValueKind.Null ? null : new BeanstalkdMessage(result.GetProperty("id").GetString()!, result.GetProperty("body").GetString()!));
        }
        public BeanstalkdTubeStatistics StatsTube(BeanstalkdTubeName tube)
        {
            var result = Next("statsTube", tube).GetProperty("properties"); return new(result.GetProperty("currentJobsReady").GetInt64(), result.GetProperty("currentJobsDelayed").GetInt64(), result.GetProperty("currentJobsReserved").GetInt64(), result.GetProperty("currentJobsBuried").GetInt64());
        }
        public BeanstalkdJobStatistics StatsJob(BeanstalkdMessage message) => new(Next("statsJob", message).GetProperty("properties").GetProperty("reserves").GetInt32());
        public void Delete(BeanstalkdMessage message) => Next("delete", message);
        public void Release(BeanstalkdMessage message, uint priority, long delay) => Next("release", message, priority, delay);
        public void Bury(BeanstalkdMessage message, uint priority = 1024) { Assert.Equal(1024U, priority); Next("bury", message); }
    }
}
