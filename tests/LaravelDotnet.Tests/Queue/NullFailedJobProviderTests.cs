using System.Text.Json;
using Amazon;
using Amazon.DynamoDBv2;
using Amazon.Runtime;
using System.Text.Json.Nodes;
using LaravelDotnet.Bus;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using LaravelDotnet.Queue.Failed;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class NullFailedJobProviderTests
{
    [Fact]
    public void ProductionNullProviderObservationsReplayWithoutParsingPayloads()
    {
        using var fixture = Fixture(); IFailedJobProvider provider = new NullFailedJobProvider(); var logged = new[] { "{}", "invalid-json", "{\"uuid\":\"ignored\"}" }.Select(payload => provider.Log("db", "q", payload, new Exception("ignored"))).ToArray();
        provider.Flush(12, "q"); var actual = new { log = logged, ids = provider.Ids(), filteredIds = provider.Ids("q"), all = provider.All(), find = provider.Find("missing"), forget = provider.Forget("missing"), forgetNull = provider.Forget(null), flush = (object?)null, count = provider.Count(), filteredCount = provider.Count("db", "q") };
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(fixture.RootElement.GetProperty("null").GetRawText()), JsonSerializer.SerializeToNode(actual)));
        Assert.Throws<NotSupportedException>(() => provider.Prune(DateTimeOffset.UtcNow));
    }
    [Fact]
    public void CountAndPruneCapabilitiesMatchTheNativeProviders()
    {
        using var fixture = Fixture(); using var db = new SqliteConnection("Data Source=:memory:"); using var client = new AmazonDynamoDBClient(new AnonymousAWSCredentials(), RegionEndpoint.USEast1);
        var providers = new Dictionary<string, IFailedJobProvider> { ["null"] = new NullFailedJobProvider(), ["database"] = new DatabaseFailedJobProvider(db), ["uuid"] = new DatabaseUuidFailedJobProvider(db), ["file"] = new FileFailedJobProvider(Path.Combine(Path.GetTempPath(), "unused-failures-" + Guid.NewGuid().ToString("N"))), ["dynamodb"] = new DynamoDbFailedJobProvider(client, "application", "table") };
        var actual = providers.ToDictionary(pair => pair.Key, pair => new { countable = pair.Value is ICountableFailedJobProvider, prunable = pair.Value is IPrunableFailedJobProvider });
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(fixture.RootElement.GetProperty("capabilities").GetRawText()), JsonSerializer.SerializeToNode(actual)));
    }
    [Fact]
    public void DisablingPersistenceStillRaisesFailureEventsAndPropagatesTheJobException()
    {
        var provider = new NullFailedJobProvider(); using var root = new ServiceCollection().AddLaravelSyncQueue().AddLaravelFailedJobs(_ => provider).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope(); var events = 0;
        scope.ServiceProvider.GetRequiredService<EventDispatcher>().Listen<JobFailed>(_ => events++);
        var error = Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<BusDispatcher>().Dispatch(new FailingCommand())); Assert.Equal("null failure", error.Message); Assert.Equal(1, events); Assert.Empty(provider.All()); Assert.Equal(0, provider.Count());
    }
    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "failed-provider-capabilities.json")));
    public sealed class FailingCommand : Queueable, IShouldQueue { public void Handle() => throw new InvalidOperationException("null failure"); }
}
