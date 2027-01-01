using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Queue.Failed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class FailedJobListingTests
{
    public sealed record NativeCase(JsonElement Fixture) { public override string ToString() => Fixture.TryGetProperty("source", out var source) ? source.GetString()! : Fixture.GetProperty("name").GetString()!; }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "failed-job-listing.json")));
        return new[] { "cases", "policies" }.SelectMany(key => document.RootElement.GetProperty(key).EnumerateArray().Select(row => new object[] { new NativeCase(row.Clone()) })).ToArray();
    }

    [Theory, MemberData(nameof(Cases))]
    public void ReplaysNativeListing(NativeCase reference)
    {
        var fixture = reference.Fixture;
        var provider = new Provider(fixture.GetProperty("providerRows").EnumerateArray().Select(row => new FailedJob(
            row.GetProperty("id").Clone(), row.GetProperty("connection").GetString()!, row.GetProperty("queue").GetString()!,
            row.GetProperty("payload").GetString()!, row.GetProperty("exception").GetString()!,
            DateTimeOffset.Parse(row.GetProperty("failed_at").GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal))).ToArray());
        var listing = new FailedJobListing(provider);
        var run = fixture.GetProperty("runs")[0]; var queue = run.GetProperty("queue").GetString();
        var rows = listing.Get(queue);
        var projected = rows.Select(row => new object?[] { row.Id, row.Connection, row.Queue, row.ClassName, row.FailedAt });
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(fixture.GetProperty("rows").GetRawText()), JsonSerializer.SerializeToNode(projected)));
        var writer = new StringWriter();
        Assert.Equal(run.GetProperty("exitCode").GetInt32(), listing.Write(writer, queue, run.GetProperty("json").GetBoolean()));
        if (run.GetProperty("json").GetBoolean())
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(run.GetProperty("output").GetString()!), JsonNode.Parse(writer.ToString())));
        foreach (var assertion in fixture.GetProperty("assertions").EnumerateArray())
        {
            if (assertion[0].GetString() == "contains") Assert.Contains(assertion[1].GetString()!, writer.ToString());
            if (assertion[0].GetString() == "notContains") Assert.DoesNotContain(assertion[1].GetString()!, writer.ToString());
        }
        if (reference.ToString() == "empty-text") Assert.Equal("No failed jobs found." + Environment.NewLine, writer.ToString());
        Assert.Equal(2, provider.Reads);
        Assert.All(fixture.GetProperty("calls").EnumerateArray(), call => Assert.Equal("all", call.GetProperty("kind").GetString()));
    }

    [Fact]
    public void DurableMetadataIsReadWithoutHydratingCommandsAndServiceIsScoped()
    {
        var payload = JsonSerializer.Serialize(new { job = "CallQueuedHandler@call", data = new { commandName = "App.Invoice", command = "{\"format\":\"laraveldotnet-command-v1\",\"alias\":\"missing\",\"data\":{}}" } });
        var storage = new Provider([new(9L, "database", "default", payload, "secret exception", DateTimeOffset.UnixEpoch)]);
        using var services = new ServiceCollection().AddLaravelFailedJobs(_ => storage).BuildServiceProvider();
        using var first = services.CreateScope(); using var second = services.CreateScope();
        var listing = first.ServiceProvider.GetRequiredService<FailedJobListing>();
        Assert.Same(listing, first.ServiceProvider.GetRequiredService<FailedJobListing>());
        Assert.NotSame(listing, second.ServiceProvider.GetRequiredService<FailedJobListing>());
        Assert.Equal("App.Invoice", Assert.Single(listing.Get()).ClassName);
        var output = new StringWriter(); listing.Write(output, json: true);
        Assert.DoesNotContain("secret", output.ToString()); Assert.DoesNotContain("command", output.ToString());
    }

    [Fact]
    public void SqliteListingPreservesStorageOrderAndFiltersWithoutDeleting()
    {
        using var database = new SqliteConnection("Data Source=:memory:"); database.Open();
        var provider = new DatabaseFailedJobProvider(database); provider.CreateRepository();
        provider.Log("database", "other", "{}", new Exception("hidden"));
        var first = provider.Log("database", "emails", "{\"job\":\"App.Send\"}", new Exception("hidden"));
        var last = provider.Log("database", "emails", "malformed", new Exception("hidden"));
        var rows = new FailedJobListing(provider).Get("emails");
        Assert.Equal(new[] { last, first }, rows.Select(row => row.Id));
        Assert.Equal(new[] { "", "App.Send" }, rows.Select(row => row.ClassName));
        Assert.Equal(3, provider.Count());
    }

    [Fact]
    public void CancellationPreventsReadingStorage()
    {
        var storage = new Provider([]); using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => new FailedJobListing(storage).Get(cancellationToken: cancellation.Token));
        Assert.Equal(0, storage.Reads);
    }

    private sealed class Provider(IReadOnlyList<FailedJob> rows) : IFailedJobProvider
    {
        public int Reads { get; private set; }
        public IReadOnlyList<FailedJob> All() { Reads++; return rows; }
        public object? Log(string connection, string queue, string payload, Exception exception) => throw new NotSupportedException();
        public IReadOnlyList<object?> Ids(string? queue = null) => throw new NotSupportedException();
        public FailedJob? Find(object? id) => throw new NotSupportedException();
        public bool Forget(object? id) => throw new NotSupportedException();
        public void Flush(double? hours = null, string? queue = null) => throw new NotSupportedException();
        public long Prune(DateTimeOffset before) => throw new NotSupportedException();
        public long Count(string? connection = null, string? queue = null) => throw new NotSupportedException();
    }
}
