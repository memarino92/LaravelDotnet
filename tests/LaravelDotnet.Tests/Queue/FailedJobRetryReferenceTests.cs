using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using LaravelDotnet.Queue.Failed;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class FailedJobRetryReferenceTests
{
    private const string NativePrefix = "Illuminate\\Tests\\Queue\\QueueRetryCommandTestJob";
    public sealed record RetryCase(JsonElement Fixture) { public override string ToString() => Fixture.GetProperty("source").GetString()!; }
    public static IEnumerable<object[]> Cases()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-retries.json")));
        return json.RootElement.GetProperty("cases").EnumerateArray().Select(item => new object[] { new RetryCase(item.Clone()) }).ToArray();
    }

    [Theory, MemberData(nameof(Cases))]
    public void AllNativeCommandCasesReplayThroughTheRetrier(RetryCase reference)
    {
        var fixture = reference.Fixture;
        var name = fixture.GetProperty("source").GetString()!; var harness = new Harness(fixture);
        var run = fixture.GetProperty("runs")[0]; var writer = new StringWriter();
        var events = new EventDispatcher(); events.Listen<JobRetryRequested>(value => harness.Calls.Add(new object?[] { "event", value.Job.Id, value.Job.Connection, value.Job.Queue, harness.NormalizePayload(value.Job.Payload) }));
        var retrier = new FailedJobRetrier(harness, connection => { harness.Calls.Add(new object?[] { "connection", connection }); return harness.Queue; }, events, clock: new FixedTime(), codec: harness.Codec);
        var failure = Record.Exception(() => retrier.Retry(new FailedJobRetryOptions
        {
            Ids = run.GetProperty("ids").EnumerateArray().Select(Value).ToArray(), Queue = run.GetProperty("queue").GetString(),
            Ranges = run.GetProperty("ranges").EnumerateArray().Select(value => value.GetString()!).ToArray()
        }, writer));
        if (run.GetProperty("error").ValueKind == JsonValueKind.Null) Assert.Null(failure);
        else Assert.Equal(run.GetProperty("error").GetProperty("message").GetString(), Assert.IsType<InvalidOperationException>(failure).Message);
        Assert.Equal(CanonicalOutput(run.GetProperty("output").GetString()!), CanonicalOutput(writer.ToString()));
        var expected = fixture.GetProperty("calls").EnumerateArray().Select(harness.CanonicalCall).ToArray();
        Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(expected), JsonSerializer.SerializeToNode(harness.Calls)), name + " boundary calls differ.");
        Assert.Equal(harness.PlannedLookups, harness.Lookups);
        if (name == "testRetriesALazyCollectionOfJobsAndDoesNotResolveThemAllEagerly") Assert.Equal(new[] { 2, 1, 0 }, harness.UnresolvedCounts);
        if (name == "testStopsRetryingWhenAJobInACollectionFailsToBePushed") Assert.Equal(new[] { "job-3" }, harness.RemainingIds);
        if (name == "testDisplaysErrorWhenTheGivenIdResolvesToAnEmptyLazyCollection") Assert.True(harness.LazyStarted);
    }

    private static string[] CanonicalOutput(string output) => output.Replace("\r", "", StringComparison.Ordinal).Split('\n')
        .Select(line => Regex.Replace(line.Trim().Replace("<duration> ", "", StringComparison.Ordinal), "^(INFO|ERROR)\\s+", ""))
        .Where(line => line.Length > 0).ToArray();
    private static object? Value(JsonElement value) => value.ValueKind switch { JsonValueKind.String => value.GetString(), JsonValueKind.Number => value.GetInt64(), JsonValueKind.Null => null, _ => throw new InvalidOperationException() };
    private static JsonElement ObjectElement(object value) => JsonSerializer.SerializeToElement(value);
    private sealed class FixedTime : TimeProvider { public override DateTimeOffset GetUtcNow() => DateTimeOffset.Parse("2026-01-01T00:00:00+00:00", global::System.Globalization.CultureInfo.InvariantCulture); }
    private sealed class PlainJob { }
    private sealed class UntilJob { public long Until { get; set; } public long RetryUntil() => Until; }
    [RetryFor(90)] private sealed class WindowJob { }
    private sealed class MissingJob { }

    private sealed class Harness : IFailedJobProvider, IFailedJobRetryLookupProvider
    {
        private sealed record Group(object? Id, string? Kind, List<KeyValuePair<object?, FailedJob>> Rows);
        private readonly List<Group> groups = [];
        private readonly Dictionary<string, JsonNode> commands = new(StringComparer.Ordinal);
        private readonly JsonElement fixture;
        private Queue<KeyValuePair<object?, FailedJob>> pending = new();
        public List<object?[]> Calls { get; } = [];
        public List<int> UnresolvedCounts { get; } = [];
        public bool LazyStarted;
        public int Lookups;
        public int PlannedLookups => groups.Count;
        public IEnumerable<string> RemainingIds => pending.Select(item => (string)item.Value.Id!);
        public IQueue Queue { get; }
        public RegisteredQueueCommandCodec Codec { get; } = new RegisteredQueueCommandCodec()
            .Register<PlainJob>(NativePrefix, _ => ObjectElement(new { }), _ => new PlainJob())
            .Register<UntilJob>(NativePrefix + "WithRetryUntil", value => ObjectElement(new { value.Until }), value => new UntilJob { Until = value.GetProperty("Until").GetInt64() })
            .Register<WindowJob>(NativePrefix + "WithRetryForAttribute", _ => ObjectElement(new { }), _ => new WindowJob())
            .Register<MissingJob>(NativePrefix + "WithMissingModel", _ => ObjectElement(new { }), _ => throw new ModelNotFoundException(typeof(MissingJob)));

        public Harness(JsonElement fixture)
        {
            this.fixture = fixture; var calls = fixture.GetProperty("calls").EnumerateArray().ToArray();
            for (var index = 0; index < calls.Length; index++)
            {
                if (calls[index].GetProperty("kind").GetString() != "find") continue;
                var args = calls[index].GetProperty("arguments"); var group = new Group(Value(args[0]), args[1].GetString(), []); groups.Add(group);
                for (var next = index + 1; next < calls.Length && calls[next].GetProperty("kind").GetString() != "find"; next++)
                {
                    if (calls[next].GetProperty("kind").GetString() != "event") continue;
                    var row = calls[next].GetProperty("arguments")[0].GetProperty("properties").GetProperty("job").GetProperty("properties");
                    object? key = Value(row.GetProperty("id"));
                    for (var after = next + 1; after < calls.Length; after++)
                    {
                        var kind = calls[after].GetProperty("kind").GetString();
                        if (kind is "event" or "find") break;
                        if (kind == "forget") { key = Value(calls[after].GetProperty("arguments")[0]); break; }
                    }
                    group.Rows.Add(new(key, new FailedJob(Value(row.GetProperty("id")), row.GetProperty("connection").GetString()!, row.GetProperty("queue").GetString()!, EncodePayload(row.GetProperty("payload").GetProperty("payload")), "failure", DateTimeOffset.UnixEpoch)));
                }
            }
            if (fixture.GetProperty("source").GetString() == "testStopsRetryingWhenAJobInACollectionFailsToBePushed")
            {
                // The original source also supplies job-3 and asserts it stays unresolved.
                var first = groups[0].Rows[0].Value; var payload = JsonNode.Parse(first.Payload)!; payload["uuid"] = "job-3";
                groups[0].Rows.Add(new("job-3", first with { Id = "job-3", Payload = payload.ToJsonString() }));
            }
            var options = calls.Any(call => call.GetProperty("kind").GetString() == "getQueueableOptions") || fixture.GetProperty("source").GetString() == "testRetriesJobWithoutQueueableOptionsWhenItsModelNoLongerExists";
            Queue = options ? new OptionsQueue(this) : new RawQueue(this);
        }

        private string EncodePayload(JsonElement original)
        {
            var payload = JsonNode.Parse(original.GetRawText())!;
            if (payload["data"] is JsonObject data && data["command"] is JsonObject marker)
            {
                var type = marker["serializedClass"]!.GetValue<string>(); object command;
                if (type.EndsWith("WithRetryUntil", StringComparison.Ordinal))
                {
                    var field = marker["state"]!.AsObject().Single(item => item.Key.EndsWith("\0retryUntil", StringComparison.Ordinal));
                    command = new UntilJob { Until = field.Value!.GetValue<long>() };
                }
                else command = type.EndsWith("WithRetryForAttribute", StringComparison.Ordinal) ? new WindowJob() : type.EndsWith("WithMissingModel", StringComparison.Ordinal) ? new MissingJob() : new PlainJob();
                var body = Codec.Capture(command).Body; commands[body] = marker.DeepClone(); data["command"] = body;
            }
            return payload.ToJsonString();
        }
        public JsonNode? NormalizePayload(string raw)
        {
            var payload = JsonNode.Parse(raw);
            if (payload?["data"] is JsonObject data && data["command"] is JsonValue command)
            {
                Assert.True(commands.TryGetValue(command.GetValue<string>(), out var original), "The opaque command body was changed during retry.");
                data["command"] = original!.DeepClone();
            }
            return payload;
        }
        public object?[] CanonicalCall(JsonElement call)
        {
            var kind = call.GetProperty("kind").GetString(); var args = call.GetProperty("arguments");
            return kind switch
            {
                "find" => [kind, Value(args[0]), args[1].GetString()],
                "event" => Event(args[0].GetProperty("properties").GetProperty("job").GetProperty("properties")),
                "connection" => [kind, Value(args[0])],
                "forget" => [kind, Value(args[0])],
                "ids" => args.GetArrayLength() == 0 ? [kind] : [kind, Value(args[0])],
                "pushRaw" => [kind, JsonNode.Parse(args[0].GetProperty("payload").GetRawText()), Value(args[1]), args[2].ValueKind == JsonValueKind.Array ? new JsonObject() : JsonNode.Parse(args[2].GetRawText())],
                "getQueueableOptions" => [kind, args[0].GetProperty("class").GetString(), Value(args[1]), JsonNode.Parse(args[2].GetProperty("payload").GetRawText())],
                _ => throw new InvalidOperationException(kind)
            };
        }
        private static object?[] Event(JsonElement row) => ["event", Value(row.GetProperty("id")), row.GetProperty("connection").GetString(), row.GetProperty("queue").GetString(), JsonNode.Parse(row.GetProperty("payload").GetProperty("payload").GetRawText())];
        public FailedJobRetryLookup FindForRetry(object? id)
        {
            var group = groups[Lookups++]; Assert.Equal(JsonSerializer.Serialize(group.Id), JsonSerializer.Serialize(id));
            Calls.Add(["find", id, group.Kind]);
            if (group.Kind is null) return FailedJobRetryLookup.Single(null);
            if (group.Kind == "stdClass") return FailedJobRetryLookup.Single(Assert.Single(group.Rows).Value);
            if (group.Kind.EndsWith("LazyCollection", StringComparison.Ordinal)) { pending = new(group.Rows); return FailedJobRetryLookup.Many(Stream()); }
            return FailedJobRetryLookup.Many(group.Rows);
        }
        private IEnumerable<KeyValuePair<object?, FailedJob>> Stream()
        { LazyStarted = true; while (pending.Count > 0) yield return pending.Dequeue(); }
        public bool Forget(object? id) { Calls.Add(["forget", id]); if (LazyStarted) UnresolvedCounts.Add(pending.Count); return true; }
        public IReadOnlyList<object?> Ids(string? queue = null) { Calls.Add(queue is null ? ["ids"] : ["ids", queue]); return groups.Select(group => group.Id).ToArray(); }
        public object? Log(string connection, string queue, string payload, Exception error) => throw new NotSupportedException();
        public IReadOnlyList<FailedJob> All() => throw new NotSupportedException();
        public FailedJob? Find(object? id) => throw new NotSupportedException();
        public void Flush(double? hours = null, string? queue = null) => throw new NotSupportedException();
        public long Prune(DateTimeOffset before) => throw new NotSupportedException();
        public long Count(string? connection = null, string? queue = null) => throw new NotSupportedException();

        private class RawQueue(Harness owner) : IQueue, IRawQueue
        {
            protected Harness Owner { get; } = owner;
            public object? PushRaw(string payload, string? queue = null, IReadOnlyDictionary<string, object?>? options = null)
            {
                var value = Owner.NormalizePayload(payload); Owner.Calls.Add(["pushRaw", value, queue, JsonSerializer.SerializeToNode(options ?? new Dictionary<string, object?>())]);
                if (Owner.fixture.GetProperty("runs")[0].GetProperty("error").ValueKind != JsonValueKind.Null && value?["uuid"]?.GetValue<string>() == "job-2") throw new InvalidOperationException("Unable to push job.");
                return null;
            }
            public object? Push(object command, string? queue = null) => throw new NotSupportedException();
            public object? Later(object delay, object command, string? queue = null) => throw new NotSupportedException();
            public void Bulk(IReadOnlyList<object> commands, string? queue = null) => throw new NotSupportedException();
        }
        private sealed class OptionsQueue(Harness owner) : RawQueue(owner), IQueueableOptionsProvider
        {
            public IReadOnlyDictionary<string, object?> GetQueueableOptions(object? command, string? queue, string payload)
            {
                var type = command switch { PlainJob => NativePrefix, UntilJob => NativePrefix + "WithRetryUntil", WindowJob => NativePrefix + "WithRetryForAttribute", _ => throw new InvalidOperationException() };
                Owner.Calls.Add(["getQueueableOptions", type, queue, Owner.NormalizePayload(payload)]);
                return new Dictionary<string, object?> { ["MySpecialOption"] = "option-1" };
            }
        }
    }
}
