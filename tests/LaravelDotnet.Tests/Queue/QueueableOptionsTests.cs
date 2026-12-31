using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using LaravelDotnet.Queue;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class QueueableOptionsTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queueable-options.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OptionsMatchAllOriginalLaravelProviderRows(string source, string json)
    {
        using var document = JsonDocument.Parse(json); var job = new Command();
        foreach (var step in document.RootElement.GetProperty("events").EnumerateArray())
        {
            var args = step.GetProperty("arguments").EnumerateArray().Select(Decode).ToArray();
            var result = step.GetProperty("method").GetString() switch
            {
                "onConnection" => job.OnConnection(args[0]), "onQueue" => job.OnQueue(args[0]),
                "allOnConnection" => job.AllOnConnection(args[0]), "allOnQueue" => job.AllOnQueue(args[0]),
                "onGroup" => job.OnGroup(args[0]), "withDeduplicator" => job.WithDeduplicator((Delegate?)args[0]),
                "delay" => job.WithDelay(args[0]), "withoutDelay" => job.WithoutDelay(),
                "afterCommit" => job.AfterCommitDispatch(), "beforeCommit" => job.BeforeCommitDispatch(),
                "through" => job.Through(args[0]), _ => throw new InvalidOperationException(),
            };
            Assert.Equal(step.GetProperty("self").GetBoolean(), ReferenceEquals(job, result));
            var snapshot = JsonSerializer.SerializeToNode(new
            {
                connection = job.Connection, queue = job.Queue, chainConnection = job.ChainConnection, chainQueue = job.ChainQueue,
                group = job.MessageGroup, delay = Value(job.Delay), afterCommit = job.AfterCommit, middleware = job.Middleware,
                deduplicator = job.Deduplicator?.DynamicInvoke("job"), debounceOwner = job.DebounceOwner, uniqueLockOwner = job.UniqueLockOwner,
            });
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(step.GetProperty("state").GetRawText()), snapshot), source + "\n" + snapshot);
        }
    }
    private static object? Value(object? value) => value switch
    {
        DateTimeOffset date => new { type = "date", value = date.ToString("yyyy-MM-ddTHH:mm:ss.ffffffzzz", CultureInfo.InvariantCulture) },
        CalendarInterval interval => new { type = "interval", seconds = interval.Seconds }, _ => value,
    };
    private static object? Decode(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null) return null;
        if (value.ValueKind == JsonValueKind.String) return value.GetString();
        if (value.ValueKind == JsonValueKind.Number) return value.GetInt64();
        if (value.ValueKind == JsonValueKind.Array) return value.EnumerateArray().Select(Decode).ToArray();
        return value.GetProperty("type").GetString() switch
        {
            "enum" => value.GetProperty("class").GetString() switch
            {
                "ConnectionEnum" => Enum.Parse<ConnectionEnum>(value.GetProperty("name").GetString()!),
                "QueueEnum" => Enum.Parse<QueueEnum>(value.GetProperty("name").GetString()!),
                "GroupName" => GroupName.Reports, "GroupCase" => GroupCase.High, _ => throw new InvalidOperationException(),
            },
            "callback" => (Func<string, string>)(job => "dedupe:" + job),
            "date" => DateTimeOffset.Parse(value.GetProperty("value").GetString()!, CultureInfo.InvariantCulture),
            "interval" => new CalendarInterval(Seconds: value.GetProperty("seconds").GetInt32()),
            "object" => new Dictionary<string, object?> { ["type"] = "object", ["name"] = value.GetProperty("name").GetString() },
            _ => throw new InvalidOperationException(value.GetRawText()),
        };
    }
    [Fact]
    public void OptionsAndDelegatesSurviveIndependentCommandSnapshots()
    {
        var prefix = new Prefix { Value = "old:" };
        var job = new Command();
        job.AllOnQueue(QueueEnum.HIGH).AllOnConnection(ConnectionEnum.REDIS).OnGroup(GroupName.Reports)
            .Through(new object?[] { "one", "two" }).WithDeduplicator((Func<string, string>)(value => prefix.Value + value));
        var snapshot = new QueueCommandSerializer().Capture(job);
        prefix.Value = "new:"; job.Middleware[0] = "changed"; job.OnQueue("changed");
        var restored = Assert.IsType<Command>(snapshot.Restore());
        Assert.Equal("high", restored.Queue); Assert.Equal("high", restored.ChainQueue); Assert.Equal("redis", restored.Connection);
        Assert.Equal("reports", restored.MessageGroup); Assert.Equal("one", restored.Middleware[0]);
        Assert.Equal("old:job", restored.Deduplicator!.DynamicInvoke("job"));
        restored.Middleware[0] = "restored";
        Assert.Equal("one", Assert.IsType<Command>(snapshot.Restore()).Middleware[0]);
    }
    [Fact]
    public void ThroughSnapshotsTheListAndRetainsMiddlewareIdentity()
    {
        var middleware = new object(); var input = new object?[] { middleware }; var job = new Command();
        Assert.Same(job, job.Through(input)); input[0] = null; Assert.Same(middleware, job.Middleware[0]);
        job.Through(null); Assert.Empty(job.Middleware); job.Through(middleware); Assert.Same(middleware, Assert.Single(job.Middleware));
    }
    private sealed class Prefix { public string Value = ""; }
    private sealed class Command : Queueable { }
    private enum ConnectionEnum { [JsonStringEnumMemberName("sqs")] SQS, [JsonStringEnumMemberName("redis")] REDIS }
    private enum QueueEnum { [JsonStringEnumMemberName("high")] HIGH, [JsonStringEnumMemberName("default")] DEFAULT }
    private enum GroupName { [JsonStringEnumMemberName("reports")] Reports }
    private enum GroupCase { [JsonStringEnumMemberName("High")] High }
}
