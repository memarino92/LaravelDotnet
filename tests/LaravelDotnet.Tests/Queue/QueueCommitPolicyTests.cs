using System.Text.Json;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class QueueCommitPolicyTests
{
    public sealed record PolicyCase(string Name, JsonElement Input) { public override string ToString() => Name; }
    internal static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-commit-policy.json")));
    public static IEnumerable<object[]> Originals()
    {
        using var fixture = Fixture();
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions")[0][1].GetBoolean()];
    }
    public static IEnumerable<PolicyCase> Policies()
    {
        using var fixture = Fixture();
        foreach (var row in fixture.RootElement.GetProperty("policies").EnumerateArray())
            yield return new(row.GetProperty("kind").GetString() + "/global=" + row.GetProperty("global") + (row.TryGetProperty("tag", out var tag) ? "/" + row.GetProperty("contract") + "/" + tag.GetString() : ""), row.Clone());
    }
    public static IEnumerable<object[]> Decisions() => Policies().SelectMany(row => new[] { new object[] { row, false }, [row, true] });
    public static IEnumerable<object[]> Transports() => Policies().Where(row => row.Input.GetProperty("kind").GetString() == "object")
        .SelectMany(row => new[] { "sync", "database", "sqs", "redis" }.Select(transport => new object[] { transport, row }));
    [Theory, MemberData(nameof(Originals))]
    public void OriginalContractAssertionsReplay(string source, bool expected)
    {
        object command = source switch
        {
            "testJobWithoutContractRespectsBeforeCommit" => new PropertyCommand(),
            "testJobWithoutContractRespectsAfterCommit" => new PropertyCommand { AfterCommit = true },
            "testJobWithContractDefaultsToAfterCommit" => new ContractCommand(),
            "testJobWithContractAndAfterCommitFalseRespectsBeforeCommit" => new ContractCommand { AfterCommit = false },
            "testJobWithContractAndExplicitAfterCommitTrueStillSchedulesAfterCommit" => new ContractCommand { AfterCommit = true },
            _ => throw new InvalidOperationException(source)
        };
        Assert.Equal(expected, QueueCommitPolicy.ShouldDispatchAfterCommit(command, false));
    }
    [Theory, MemberData(nameof(Decisions))]
    public void NativeProductionDecisionsReplayForPropertiesAndFields(PolicyCase row, bool field)
        => Assert.Equal(row.Input.GetProperty("defer").GetBoolean(), QueueCommitPolicy.ShouldDispatchAfterCommit(Command(row, field), row.Input.GetProperty("global").GetBoolean()));
    [Theory, MemberData(nameof(Transports))]
    public void ActualTransportSubmissionUsesTheNativeDecision(string transport, PolicyCase row) => VerifyTransport(transport, row);

    internal static void VerifyTransport(string transport, PolicyCase row)
    {
        var deferred = row.Input.GetProperty("defer").GetBoolean(); using var probe = new Probe(transport, row.Input.GetProperty("global").GetBoolean());
        probe.Queue.Push(Command(row));
        Assert.Equal(deferred ? 1 : 0, probe.Transactions.Committed.Count); Assert.Equal(deferred ? 0 : 1, probe.Count());
        foreach (var callback in probe.Transactions.Committed) callback();
        Assert.Equal(1, probe.Count()); Assert.Empty(probe.Transactions.RolledBack);
    }
    [Theory]
    [InlineData("sync")]
    [InlineData("database")]
    [InlineData("sqs")]
    [InlineData("redis")]
    public void MissingTransactionManagerSubmitsImmediately(string transport) => VerifyMissingManager(transport);
    internal static void VerifyMissingManager(string transport)
    {
        using var probe = new Probe(transport, true, hasManager: false); probe.Queue.Push(new ContractCommand()); Assert.Equal(1, probe.Count()); Assert.Empty(probe.Transactions.Committed);
    }
    private static object Command(PolicyCase row, bool field = false)
    {
        var value = row.Input;
        if (value.GetProperty("kind").GetString() == "handler") return "handler";
        if (value.GetProperty("kind").GetString() == "closure") return (Action)(() => { });
        var contract = value.GetProperty("contract").GetBoolean();
        if (value.GetProperty("tag").GetString() == "unset") return contract ? new ContractWithoutOverride() : new WithoutOverride();
        var configured = Read(value.GetProperty("value"));
        if (field) return contract ? new ContractField { AfterCommit = configured } : new FieldCommand { AfterCommit = configured };
        return contract ? new ContractCommand { AfterCommit = configured } : new PropertyCommand { AfterCommit = configured };
    }
    private static object? Read(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null, JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.GetInt64(), JsonValueKind.Array => value.EnumerateArray().Select(Read).ToArray(), _ => throw new InvalidOperationException()
    };
    public class WithoutOverride : IShouldQueue { public void Handle(Trace trace) => trace.Count++; }
    public sealed class ContractWithoutOverride : WithoutOverride, IShouldQueueAfterCommit { }
    public class PropertyCommand : WithoutOverride { public object? AfterCommit { get; set; } }
    public sealed class ContractCommand : PropertyCommand, IShouldQueueAfterCommit { }
    public class FieldCommand : WithoutOverride { public object? AfterCommit; }
    public sealed class ContractField : FieldCommand, IShouldQueueAfterCommit { }
    public sealed class Trace { public int Count; }
    internal sealed class RecordingTransactions : IQueueTransactions
    {
        public List<Func<object?>> Committed { get; } = []; public List<Action> RolledBack { get; } = [];
        public object? AddCallback(Func<object?> callback) { Committed.Add(callback); return null; }
        public void AddCallbackForRollback(Action callback) => RolledBack.Add(callback);
    }
    internal sealed class Probe : IDisposable
    {
        private readonly List<IDisposable> owned = []; private readonly Action? cleanup;
        public RecordingTransactions Transactions { get; } = new();
        public IQueue Queue { get; }
        public Func<long> Count { get; }
        public Probe(string transport, bool global, bool hasManager = true)
        {
            var trace = new Trace(); var root = Own(new ServiceCollection().AddSingleton(trace).AddLaravelQueues().BuildServiceProvider()); var scope = Own(root.CreateScope());
            var provider = scope.ServiceProvider; var manager = hasManager ? Transactions : null;
            var codec = new RegisteredQueueCommandCodec().RegisterJson<WithoutOverride>("none").RegisterJson<ContractWithoutOverride>("contract-none")
                .RegisterJson<PropertyCommand>("property").RegisterJson<ContractCommand>("contract").RegisterJson<FieldCommand>("field").RegisterJson<ContractField>("contract-field");
            switch (transport)
            {
                case "sync": Queue = new SyncQueue(provider, global, transactions: manager); Count = () => trace.Count; break;
                case "database":
                    var database = Own(new SqliteConnection("Data Source=:memory:")); database.Open();
                    var sql = new DatabaseQueue(database, codec: codec, dispatchAfterCommit: global, transactions: manager, services: provider); sql.CreateRepository(); Queue = sql; Count = () => sql.Size(); break;
                case "sqs":
                    var handler = Own(new SqsQueueTests.ScriptedHandler()); handler.Replies.Enqueue("{\"MessageId\":\"id\"}"); var client = Own(SqsQueueTests.Client(handler));
                    Queue = new SqsQueue(client, "emails", dispatchAfterCommit: global, codec: codec, services: provider, transactions: manager); Count = () => handler.Requests.Count; break;
                case "redis":
                    var connection = Own(ConnectionMultiplexer.Connect((Environment.GetEnvironmentVariable("LARAVELDOTNET_REDIS_ENDPOINT") ?? throw new InvalidOperationException("Missing owned Redis endpoint.")) + ",abortConnect=true,syncTimeout=5000"));
                    var redis = new RedisQueue(connection, new() { Prefix = "commit:" + Guid.NewGuid().ToString("N") + ":", AfterCommit = global, Cluster = false }, codec, provider, transactions: manager);
                    Queue = redis; Count = () => redis.Size(); cleanup = () => redis.Clear(); break;
                case "beanstalkd":
                    var endpoint = Environment.GetEnvironmentVariable("LARAVELDOTNET_BEANSTALKD_ENDPOINT") ?? throw new InvalidOperationException("Missing owned Beanstalkd endpoint."); var separator = endpoint.LastIndexOf(':');
                    var beanClient = Own(new BeanstalkdClient(endpoint[..separator], int.Parse(endpoint[(separator + 1)..], System.Globalization.CultureInfo.InvariantCulture)));
                    var name = "commit-" + Guid.NewGuid().ToString("N"); beanClient.UseTube(new(name));
                    var bean = new BeanstalkdQueue(beanClient, new() { DefaultQueue = name, AfterCommit = global }, codec, provider, transactions: manager);
                    Queue = bean; Count = () => bean.Size(); cleanup = () => { while (bean.Pop() is { } job) job.Delete(); }; break;
                default: throw new InvalidOperationException(transport);
            }
        }
        private T Own<T>(T value) where T : IDisposable { owned.Add(value); return value; }
        public void Dispose() { try { cleanup?.Invoke(); } finally { foreach (var item in owned.AsEnumerable().Reverse()) item.Dispose(); } }
    }
}

[Trait("RequiresBeanstalkd", "true")]
public sealed class BeanstalkdQueueCommitPolicyTests
{
    public static IEnumerable<object[]> Cases() => QueueCommitPolicyTests.Policies().Where(row => row.Input.GetProperty("kind").GetString() == "object").Select(row => new object[] { row });
    [Theory, MemberData(nameof(Cases))]
    public void ActualTransportSubmissionUsesTheNativeDecision(QueueCommitPolicyTests.PolicyCase row) => QueueCommitPolicyTests.VerifyTransport("beanstalkd", row);
    [Fact]
    public void MissingTransactionManagerSubmitsImmediately() => QueueCommitPolicyTests.VerifyMissingManager("beanstalkd");
}
