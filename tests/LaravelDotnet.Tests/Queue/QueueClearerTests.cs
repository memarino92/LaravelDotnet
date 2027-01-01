using System.Text.Json;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class QueueClearerTests
{
    public sealed record NativeCase(JsonElement Fixture) { public override string ToString() => Fixture.TryGetProperty("source", out var source) ? source.GetString()! : Fixture.GetProperty("name").GetString()!; }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-clearing.json")));
        return new[] { "cases", "policies" }.SelectMany(key => document.RootElement.GetProperty(key).EnumerateArray().Select(row => new object[] { new NativeCase(row.Clone()) })).ToArray();
    }

    [Theory, MemberData(nameof(Cases))]
    public void ReplaysNativeClearCommands(NativeCase reference)
    {
        var fixture = reference.Fixture; var run = fixture.GetProperty("runs")[0]; var name = reference.ToString();
        var queue = new Clearable(fixture.GetProperty("counts").EnumerateObject().ToDictionary(row => row.Name, row => row.Value.GetInt64()));
        var connections = new List<string>();
        using var services = new ServiceCollection().AddLaravelQueues(options =>
        {
            options.DefaultConnection = "redis";
            foreach (var connection in new[] { "redis", "custom" }) options.AddConnection(connection, _ =>
            {
                connections.Add(connection); return name == "unsupported" ? new NullQueue() : queue;
            }, fixture.GetProperty("defaultQueue").GetString());
        }).BuildServiceProvider();
        using var scope = services.CreateScope(); var writer = new StringWriter(); int? result = null;
        var error = Record.Exception(() => result = scope.ServiceProvider.GetRequiredService<QueueClearer>().Clear(new()
        {
            Connection = run.GetProperty("connection").GetString(), Queues = run.GetProperty("queue").GetString(), Prohibited = name == "prohibited"
        }, writer));
        if (run.GetProperty("error").ValueKind == JsonValueKind.Null) Assert.Null(error);
        else Assert.Equal(run.GetProperty("error").GetString(), Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Equal(run.GetProperty("exitCode").ValueKind == JsonValueKind.Null ? null : (int?)run.GetProperty("exitCode").GetInt32(), result);
        Assert.Equal(fixture.GetProperty("cleared").EnumerateArray().Select(value => value.GetString()), queue.Cleared);
        Assert.Equal(fixture.GetProperty("calls").EnumerateArray().Where(call => call.GetProperty("kind").GetString() == "connection").Select(call => call.GetProperty("arguments")[0].GetString()), connections);
        var native = run.GetProperty("output").GetString()!.Trim();
        if (native.Length != 0)
        {
            var prefix = native.IndexOf("  ", StringComparison.Ordinal);
            Assert.Equal(prefix < 0 ? native : native[(prefix + 2)..].Trim(), writer.ToString().Trim());
        }
    }

    [Theory]
    [InlineData(false, false, 1)]
    [InlineData(false, true, 0)]
    [InlineData(true, false, 0)]
    public void ProductionGuardRunsBeforeResolvingConnection(bool force, bool accepted, int expected)
    {
        var queue = new Clearable(new() { ["default"] = 1 }); var resolutions = 0; var confirmations = 0;
        using var services = new ServiceCollection().AddLaravelQueues(options => options.AddConnection("custom", _ => { resolutions++; return queue; })).BuildServiceProvider();
        using var scope = services.CreateScope();
        var result = scope.ServiceProvider.GetRequiredService<QueueClearer>().Clear(new() { Connection = "custom", IsProduction = true, Force = force }, confirm: () => { confirmations++; return accepted; });
        Assert.Equal(expected, result); Assert.Equal(expected == 0 ? 1 : 0, resolutions); Assert.Equal(force ? 0 : 1, confirmations);
    }

    [Fact]
    public void DatabaseRegistrationUsesConfiguredDefaultQueueAndPreservesOtherQueues()
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open();
        var storage = new DatabaseQueue(database, defaultQueue: "emails"); storage.CreateRepository();
        storage.PushRaw("{}", "emails"); storage.PushRaw("{}", "other");
        using var services = new ServiceCollection().AddLaravelDatabaseQueue(_ => database, _ => new RegisteredQueueCommandCodec(), defaultQueue: "emails").BuildServiceProvider();
        using var scope = services.CreateScope(); var clearer = scope.ServiceProvider.GetRequiredService<QueueClearer>();
        Assert.Equal(0, clearer.Clear(new())); Assert.Equal(0, storage.Size("emails")); Assert.Equal(1, storage.Size("other"));
        Assert.Same(clearer, scope.ServiceProvider.GetRequiredService<QueueClearer>());
    }

    [Fact]
    public void CancellationAfterClearDoesNotAdvanceToAnotherQueue()
    {
        using var cancellation = new CancellationTokenSource(); var queue = new Clearable(new()) { AfterClear = cancellation.Cancel };
        using var services = new ServiceCollection().AddLaravelQueues(options => options.AddConnection("custom", _ => queue)).BuildServiceProvider();
        using var scope = services.CreateScope();
        Assert.Throws<OperationCanceledException>(() => scope.ServiceProvider.GetRequiredService<QueueClearer>().Clear(new() { Connection = "custom", Queues = "first,second" }, cancellationToken: cancellation.Token));
        Assert.Equal(new[] { "first" }, queue.Cleared);
    }

    private sealed class Clearable(Dictionary<string, long> counts) : IQueue, IClearableQueue
    {
        public List<string> Cleared { get; } = [];
        public Action? AfterClear { get; init; }
        public long Clear(string? queue = null) { Cleared.Add(queue!); if (queue == "explode") throw new InvalidOperationException("clear failed"); AfterClear?.Invoke(); return counts.GetValueOrDefault(queue!); }
        public object? Push(object command, string? queue = null) => throw new NotSupportedException();
        public object? Later(object delay, object command, string? queue = null) => throw new NotSupportedException();
        public void Bulk(IReadOnlyList<object> commands, string? queue = null) => throw new NotSupportedException();
    }
}
