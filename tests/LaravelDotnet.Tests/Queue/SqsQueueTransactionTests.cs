using System.Text.Json;
using System.Text.Json.Nodes;
using System.Transactions;
using LaravelDotnet.Bus;
using LaravelDotnet.Cache;
using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class SqsQueueTransactionTests
{
    internal static bool IsReferenceCase(string source) => source is "testBulkDefersAfterCommitJobsUntilTheTransactionCommits" or "testBulkRegistersRollbackCallbacksForUniqueAfterCommitJobs";
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sqs-queue.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) if (IsReferenceCase(row.GetProperty("source").GetString()!)) yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalDeferredBatchAssertionsReplay(string source, string expected)
    {
        using var handler = new SqsQueueTests.ScriptedHandler(); using var client = SqsQueueTests.Client(handler); var transactions = new RecordingTransactions(); var observed = new List<object?[]>();
        var codec = new RegisteredQueueCommandCodec().RegisterJson<Command>("command").RegisterJson<UniqueCommand>("unique");
        var queue = new SqsQueue(client, "emails", "https://sqs.someregion.amazonaws.com/1234567891011/", codec: codec, transactions: transactions);
        var unique = source == "testBulkRegistersRollbackCallbacksForUniqueAfterCommitJobs";
        var command = unique ? new UniqueCommand { AfterCommit = true } : new Command { AfterCommit = true, Value = 42 };
        queue.BulkCommands([command], "emails"); var commit = Assert.Single(transactions.Committed);
        if (unique)
        {
            Assert.Single(transactions.RolledBack)(); Assert.Empty(handler.Requests);
        }
        else
        {
            Assert.NotNull(commit); observed.Add(["notNull", true]); Assert.Empty(handler.Requests); observed.Add(["false", false]); command.Value = 99;
            handler.Observe = (operation, _) => observed.Add(["same", operation]); handler.Replies.Enqueue("{\"Successful\":[],\"Failed\":[]}"); commit();
            Assert.Single(handler.Requests); observed.Add(["true", true]);
            using var payload = JsonDocument.Parse(handler.Requests[0].Body["Entries"]![0]!["MessageBody"]!.GetValue<string>());
            var snapshot = codec.Decode(payload.RootElement.GetProperty("data").GetProperty("command").GetString()!); Assert.Equal(42, Assert.IsType<Command>(snapshot.Restore()).Value);
        }
        observed.Add(["same", handler.Replies.Count]); Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(observed)), source);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AmbientRollbackReleasesOwnedLeaseAndPreservesReplacementOwners(bool replacement)
    {
        using var handler = new SqsQueueTests.ScriptedHandler(); using var client = SqsQueueTests.Client(handler);
        using var root = new ServiceCollection().AddLaravelSqsQueue(_ => client, _ => new RegisteredQueueCommandCodec().RegisterJson<UniqueCommand>("unique"), defaultQueue: "emails", prefix: "https://sqs.us-east-1.amazonaws.com/123").BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider; var unique = services.GetRequiredService<UniqueLock>(); var job = new UniqueCommand { AfterCommit = true };
        Assert.True(unique.Acquire(job)); var store = services.GetRequiredService<ArrayCacheStore>(); var key = UniqueLock.GetKey(job); string? replacementOwner = null;
        using (new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
        {
            Assert.IsType<SqsQueue>(services.GetRequiredService<QueueManager>().Connection()).BulkCommands([job]);
            if (replacement) { unique.Release(job); var newer = store.Lock(key); Assert.True(newer.Acquire()); replacementOwner = newer.Owner; }
        }
        await services.GetRequiredService<QueueTransactions>().Completion;
        if (replacement) { Assert.True(store.RestoreLock(key, replacementOwner!).IsOwnedByCurrentProcess()); store.RestoreLock(key, replacementOwner!).Release(); }
        else { var available = store.Lock(key); Assert.True(available.Acquire()); available.Release(); }
        Assert.Empty(handler.Requests);
    }

    public class Command : Queueable, IShouldQueue { public int Value { get; set; } public void Handle() { } }
    public sealed class UniqueCommand : Command, IShouldBeUnique { }
    private sealed class RecordingTransactions : IQueueTransactions
    {
        public List<Func<object?>> Committed { get; } = [];
        public List<Action> RolledBack { get; } = [];
        public object? AddCallback(Func<object?> callback) { Committed.Add(callback); return null; }
        public void AddCallbackForRollback(Action callback) => RolledBack.Add(callback);
    }
}
