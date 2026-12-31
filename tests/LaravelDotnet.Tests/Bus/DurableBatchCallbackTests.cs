using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Bus;
using LaravelDotnet.Bus.Events;
using LaravelDotnet.Encryption;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Support;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Bus;

public sealed class DurableBatchCallbackTests
{
    public static IEnumerable<object[]> NativeCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "batch-dispatch.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
            if (row.GetProperty("source").GetString() == "accounting-callbacks") yield return [row.GetProperty("allow").GetBoolean(), row.GetRawText()];
    }
    [Theory, MemberData(nameof(NativeCases))]
    public void DurableNamedCallbacksMatchNativeFunctionCallbacks(bool allow, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement; using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        var trace = new List<object?>(); var observedEvents = new List<object?>(); var registry = new BatchCallbackRegistry();
        foreach (var kind in new[] { "progress", "then", "catch", "finally", "failure" })
            registry.Register(kind, (Action<Batch, Exception?>)((batch, error) => trace.Add(new object?[] { kind, State(batch), error?.Message })));
        using var root = Services(db, registry); using var scope = root.CreateScope(); var services = scope.ServiceProvider; var repository = (SqliteBatchRepository)services.GetRequiredService<IBatchRepository>(); repository.CreateRepository();
        var events = services.GetRequiredService<EventDispatcher>(); events.Listen<BatchStarted>(value => { observedEvents.Add(new object?[] { "BatchStarted", State(value.Batch), null }); }); events.Listen<BatchFinished>(value => { observedEvents.Add(new object?[] { "BatchFinished", State(value.Batch), null }); }); events.Listen<BatchCanceled>(value => { observedEvents.Add(new object?[] { "BatchCanceled", State(value.Batch), value.Exception?.Message }); });
        var pending = new PendingBatch(services, []).Progress(BatchCallback.Named("progress")).Then(BatchCallback.Named("then")).Catch(BatchCallback.Named("catch")).Finally(BatchCallback.Named("finally")).AllowFailures(allow ? new Delegate[] { BatchCallback.Named("failure") } : false);
        var current = repository.Store(options: pending.Options).Add(new object[] { new Command(), new Command() });
        var observed = new List<object> { new { state = State(current), trace = trace.ToArray(), events = observedEvents.ToArray() } };
        var index = 0; foreach (var operation in row.GetProperty("sequence").EnumerateArray())
        {
            if (operation.GetString() == "success") current.RecordSuccessfulJob("job"); else current.RecordFailedJob("job", new InvalidOperationException("failure-" + index));
            observed.Add(new { state = State(current.Fresh()!), trace = trace.ToArray(), events = observedEvents.ToArray() }); index++;
        }
        AssertJson(row.GetProperty("steps"), observed);
    }
    [Fact]
    public void ReopenedDatabaseResolvesHandlersFromTheNewApplicationAndCurrentScope()
    {
        var path = Path.Combine(Path.GetTempPath(), "laravel-named-callbacks-" + Guid.NewGuid().ToString("N") + ".sqlite"); string batchId;
        try
        {
            using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                db.Open(); using var first = Services(db, new BatchCallbackRegistry().Register("done", (Action)(() => throw new Exception("old application handler")))); using var scope = first.CreateScope();
                var repository = (SqliteBatchRepository)scope.ServiceProvider.GetRequiredService<IBatchRepository>(); repository.CreateRepository();
                var pending = new PendingBatch(scope.ServiceProvider, []).Then(BatchCallback.Named("done")); var batch = repository.Store(options: pending.Options); batchId = batch.Id; repository.IncrementTotalJobs(batchId, 1);
                using var command = db.CreateCommand(); command.CommandText = "SELECT options FROM job_batches"; var bytes = Assert.IsType<byte[]>(command.ExecuteScalar()); var text = Encoding.UTF8.GetString(bytes); Assert.Contains("done", text); Assert.DoesNotContain("managed-batch:", text); Assert.DoesNotContain("System.Private.CoreLib", text);
            }
            using var reopened = new SqliteConnection($"Data Source={path};Pooling=False"); reopened.Open(); var called = new List<Guid>();
            var registry = new BatchCallbackRegistry().Register("done", provider => (Action<Batch>)(_ => called.Add(provider.GetRequiredService<ScopeMarker>().Id)));
            using var second = Services(reopened, registry); using var nextScope = second.CreateScope(); var services = nextScope.ServiceProvider; var batchFromDisk = services.GetRequiredService<IBatchRepository>().Find(batchId)!;
            batchFromDisk.RecordSuccessfulJob("job"); Assert.Equal(services.GetRequiredService<ScopeMarker>().Id, Assert.Single(called)); Assert.True(batchFromDisk.Fresh()!.Finished());
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
    [Fact]
    public void EncodingIsDeterministicAndUnnamedOptionGraphsKeepTheirOriginalFormat()
    {
        var options = new Dictionary<string, object?> { ["then"] = new Delegate[] { BatchCallback.Named("a:λ") } }; var codec = new PhpBatchOptionsSerializer(); Assert.Equal(codec.Serialize(options), new PhpBatchOptionsSerializer().Serialize(options));
        var array = new PhpArray { [new byte[] { 0xff }] = new byte[] { 0xfe }, ["value"] = 42L }; var envelope = new PhpObject("Data"); envelope.Properties["123"] = "numeric property"; array["self"] = array;
        var ordinary = new Dictionary<string, object?> { ["array"] = array, ["alias"] = array, ["object"] = envelope, ["property-array"] = envelope.Properties };
        var native = PhpSerialization.Serialize(ordinary); Assert.Equal(native, codec.Serialize(ordinary));
        var expected = Assert.IsType<PhpArray>(PhpSerialization.Deserialize(native)).ToDictionary(pair => pair.Key.ToString()!, pair => pair.Value);
        Assert.Equal(PhpSerialization.Serialize(expected), PhpSerialization.Serialize(codec.Deserialize(native)));
        Assert.Throws<ArgumentException>(() => codec.Serialize(new Dictionary<string, object?> { ["then"] = (Action)(() => { }) }));
    }
    [Fact]
    public void UnknownObjectEnvelopesRemainDataAndMalformedNamedReferencesFailClearly()
    {
        var codec = new PhpBatchOptionsSerializer(); var unknown = new PhpObject("Application\\Data"); unknown.Properties["name"] = "value";
        Assert.IsType<PhpObject>(codec.Deserialize(PhpSerialization.Serialize(new Dictionary<string, object?> { ["object"] = unknown }))["object"]);
        var invalid = new PhpObject("LaravelDotnet\\Bus\\NamedBatchCallback"); invalid.Properties["name"] = 42;
        Assert.Throws<InvalidDataException>(() => codec.Deserialize(PhpSerialization.Serialize(new Dictionary<string, object?> { ["then"] = new[] { invalid } })));
    }
    [Fact]
    public void MissingNamesAreReportedAndCustomRegistriesArePreserved()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var reports = new Reports(); var custom = new CustomRegistry();
        using var root = new ServiceCollection().AddSingleton<IBatchCallbackRegistry>(custom).AddSingleton<IQueueExceptionReporter>(reports).AddLaravelBatches().AddScoped<IBatchRepository>(provider => new SqliteBatchRepository(db, services: provider)).BuildServiceProvider(validateScopes: true);
        using var scope = root.CreateScope(); var services = scope.ServiceProvider; Assert.Same(custom, services.GetRequiredService<IBatchCallbackRegistry>()); var repository = (SqliteBatchRepository)services.GetRequiredService<IBatchRepository>(); repository.CreateRepository();
        var batch = repository.Store(options: new Dictionary<string, object?> { ["then"] = new Delegate[] { BatchCallback.Named("missing") }, ["finally"] = new Delegate[] { BatchCallback.Named("valid") } }); repository.IncrementTotalJobs(batch.Id, 1); batch.Fresh()!.RecordSuccessfulJob("job");
        Assert.IsType<KeyNotFoundException>(Assert.Single(reports.Errors)); Assert.Equal(new[] { "missing", "valid" }, custom.Names); Assert.True(batch.Fresh()!.Finished());
    }
    [Fact]
    public void DecodedPhpArrayCallbackListsRetainTheirHandlers()
    {
        var codec = new PhpBatchOptionsSerializer(); var decoded = codec.Deserialize(codec.Serialize(new Dictionary<string, object?> { ["then"] = new Delegate[] { BatchCallback.Named("done") } }));
        using var services = new ServiceCollection().BuildServiceProvider(); var pending = new PendingBatch(services, []) { Options = new(decoded) }; Assert.Single(pending.ThenCallbacks());
    }
    [Fact]
    public void DeeplyNestedCallbackDescriptorsAreProcessedWithoutRecursiveGraphTraversal()
    {
        object? nested = BatchCallback.Named("deep"); for (var index = 0; index < 1024; index++) nested = new object?[] { nested };
        var codec = new PhpBatchOptionsSerializer(); var restored = codec.Deserialize(codec.Serialize(new Dictionary<string, object?> { ["nested"] = nested }))["nested"];
        for (var index = 0; index < 1024; index++) restored = Assert.IsAssignableFrom<PhpValueArray>(restored)[0L];
        Assert.IsType<Action<Batch, Exception?>>(restored);
    }
    private static ServiceProvider Services(SqliteConnection db, BatchCallbackRegistry registry) => new ServiceCollection().AddSingleton(registry).AddLaravelBatches().AddScoped<ScopeMarker>()
        .AddLaravelBus(options => options.QueueResolver = (_, _) => new NoQueue()).AddScoped<IBatchRepository>(provider => new SqliteBatchRepository(db, services: provider)).BuildServiceProvider(validateScopes: true);
    private static object State(Batch batch) => new { total = batch.TotalJobs, pending = batch.PendingJobs, failed = batch.FailedJobs, failedIds = batch.FailedJobIds, finished = batch.Finished(), cancelled = batch.Cancelled() };
    private static void AssertJson(JsonElement expected, object? actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(actual)), "Expected: " + expected + "\nActual: " + JsonSerializer.Serialize(actual));
    private sealed class ScopeMarker { public Guid Id { get; } = Guid.NewGuid(); }
    private sealed class Command : IBatchable { public string? BatchId { get; set; } public BatchFake? FakeBatch { get; set; } }
    private sealed class NoQueue : IQueue { public object? Push(object command, string? queue = null) => null; public object? Later(object delay, object command, string? queue = null) => null; public void Bulk(IReadOnlyList<object> commands, string? queue = null) { } }
    private sealed class Reports : IQueueExceptionReporter { public List<Exception> Errors { get; } = []; public void Report(Exception error) => Errors.Add(error); }
    private sealed class CustomRegistry : IBatchCallbackRegistry { public List<string> Names { get; } = []; public Delegate Resolve(string name, IServiceProvider services) { Names.Add(name); if (name == "missing") throw new KeyNotFoundException(name); return (Action)(() => { }); } }
}
