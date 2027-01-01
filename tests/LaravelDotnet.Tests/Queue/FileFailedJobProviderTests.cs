using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Cache;
using LaravelDotnet.Bus;
using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;
using LaravelDotnet.Queue.Failed;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public class FileFailedJobProviderTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "file-failed-jobs.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions").GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void OriginalFilesystemAssertionsReplay(string source, string expected)
    {
        var path = Path.Combine(Path.GetTempPath(), "laravel-file-failure-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var clock = new Clock(); var provider = new FileFailedJobProvider(path, clock: clock); var counter = 0; var errors = new Dictionary<string, string>(); var assertions = new List<object?[]>();
            string Add(string connection = "connection", string queue = "queue")
            {
                var id = "00000000-0000-4000-8000-" + (++counter).ToString("D12", CultureInfo.InvariantCulture); var error = new Exception($"Something went wrong at job [{id}]."); errors[id] = error.ToString();
                Assert.Equal(id, provider.Log(connection, queue, JsonSerializer.Serialize(new { uuid = id }), error)); return id;
            }
            object Shape(FailedJob job)
            {
                Assert.Equal(errors[(string)job.Id!], job.Exception);
                return new { id = job.Id, connection = job.Connection, queue = job.Queue, payload = job.Payload, exception = "<exception>", failed_at = job.FailedAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), failed_at_timestamp = job.FailedAt.ToUnixTimeSeconds() };
            }
            void Same(object? value) => assertions.Add(["same", value]);
            void Empty() => assertions.Add(["empty", provider.All().Count == 0]);
            void Null(object? value) => assertions.Add(["null", value is null]);
            void Count() => assertions.Add(["count", provider.All().Count]);
            switch (source)
            {
                case "testCanLogFailedJobs": Add(); assertions.Add(["equals", provider.All().Select(Shape).ToArray()]); break;
                case "testCanRetrieveAllFailedJobs": Add(); Add(); assertions.Add(["equals", provider.All().Select(Shape).ToArray()]); break;
                case "testCanFindFailedJobs": var id = Add(); assertions.Add(["equals", Shape(provider.Find(id)!)]); break;
                case "testNullIsReturnedIfJobNotFound": Null(provider.Find(Guid.Empty)); break;
                case "testCanForgetFailedJobs": var forgotten = Add(); provider.Forget(forgotten); Null(provider.Find(forgotten)); break;
                case "testCanFlushFailedJobs": Add(); Add(); provider.Flush(); Empty(); break;
                case "testCanFlushFailedJobsForASingleQueue": Add(queue: "emails"); Add(queue: "emails"); Add(queue: "default"); provider.Flush(queue: "emails"); Count(); Same(provider.All().Single().Queue); break;
                case "testCanFlushFailedJobsForASingleQueueByHours": Add(queue: "emails"); Add(queue: "default"); clock.Now = clock.Now.AddHours(10); Add(queue: "emails"); provider.Flush(5, "emails"); Count(); Same(provider.Count(queue: "emails")); Same(provider.Count(queue: "default")); break;
                case "testCanPruneFailedJobs":
                case "testCanPruneFailedJobsWithRelativeHours": Add(); Add(); provider.Prune(clock.Now.AddHours(source.EndsWith("Hours", StringComparison.Ordinal) ? 1 : 24)); Empty(); Add(); Add(); provider.Prune(clock.Now.AddHours(source.EndsWith("Hours", StringComparison.Ordinal) ? -1 : -24)); Count(); break;
                case "testEmptyFailedJobsByDefault": Empty(); break;
                case "testJobsCanBeCounted": Same(provider.Count()); Add("database", "default"); Same(provider.Count()); Add("database", "default"); Add("another-connection", "another-queue"); Same(provider.Count()); break;
                case "testJobsCanBeCountedByConnection": Add("connection-1", "default"); Add("connection-2", "default"); Same(provider.Count("connection-1")); Same(provider.Count("connection-2")); Add("connection-1", "default"); Same(provider.Count("connection-1")); Same(provider.Count("connection-2")); break;
                case "testJobsCanBeCountedByQueue": Add("database", "queue-1"); Add("database", "queue-2"); Same(provider.Count(queue: "queue-1")); Same(provider.Count(queue: "queue-2")); Add("database", "queue-1"); Same(provider.Count(queue: "queue-1")); Same(provider.Count(queue: "queue-2")); break;
                case "testJobsCanBeCountedByQueueAndConnection": Add("connection-1", "queue-99"); Add("connection-1", "queue-99"); Add("connection-2", "queue-99"); Add("connection-1", "queue-1"); Add("connection-2", "queue-1"); Add("connection-2", "queue-1"); Same(provider.Count("connection-1", "queue-99")); Same(provider.Count("connection-2", "queue-99")); Same(provider.Count("connection-1", "queue-1")); Same(provider.Count("connection-2", "queue-1")); break;
                default: throw new InvalidOperationException(source);
            }
            AssertJson(expected, assertions);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
    [Fact]
    public void NativeRetentionStrictFiltersPruningAndMalformedDocumentObservationsReplay()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "file-failed-jobs.json")));
        var path = Path.Combine(Path.GetTempPath(), "laravel-file-edges-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            foreach (var row in fixture.RootElement.GetProperty("edges").EnumerateArray())
            {
                File.WriteAllText(path, "[]"); var clock = new Clock(); var provider = new FileFailedJobProvider(path, clock: clock); object observed; var kind = row.GetProperty("kind").GetString();
                void Add(object? id, string queue = "q") => provider.Log("db", queue, JsonSerializer.Serialize(new { uuid = id }), new Exception("failure"));
                switch (kind)
                {
                    case "retention": foreach (var id in new[] { 1, 2, 3, 4 }) Add(id); var limit = row.GetProperty("limit").GetInt32(); var limited = new FileFailedJobProvider(path, limit, clock: clock); var returned = limited.Log("db", "q", "{\"uuid\":5}", new Exception("failure")); observed = new { kind, limit, returned, ids = limited.Ids() }; break;
                    case "strict-ids-filters": Add(1, "0"); Add("1", ""); observed = new { kind, integer = provider.Find(1)!.Id, @string = provider.Find("1")!.Id, countZero = provider.Count(queue: "0"), countEmpty = provider.Count(queue: ""), idsZero = provider.Ids("0"), idsEmpty = provider.Ids("") }; break;
                    case "numeric-queue-ids": Add(1, "01"); Add(2, "1"); Add(3, "2"); var matched = provider.Ids("1"); var strictCount = provider.Count(queue: "1"); provider.Flush(queue: "1"); observed = new { kind, matched, strictCount, remaining = provider.Ids() }; break;
                    case "lock-on-failure": var cache = new CacheRepository(new ArrayCacheStore()); var resolutions = 0; var failing = new FileFailedJobProvider(Path.Combine(path + ".missing", "failures.json"), lockProviderResolver: () => { resolutions++; return cache; }); failing.All(); failing.Count(); failing.Ids(); failing.Find("missing"); var before = resolutions; Assert.Throws<DirectoryNotFoundException>(() => failing.Flush()); var probe = cache.Store.Lock("laravel-failed-jobs"); var available = probe.Acquire(); probe.Release(); observed = new { kind, before, after = resolutions, available }; break;
                    case "inclusive-prune": Add("now"); Assert.Equal(1, provider.Prune(clock.Now)); observed = new { kind, count = provider.Count() }; break;
                    case "flush-future": Add("now"); clock.Now = clock.Now.AddDays(1); Add("future"); clock.Now = clock.Now.AddDays(-1); provider.Flush(); observed = new { kind, ids = provider.Ids() }; break;
                    case "deep-payload": var payload = row.GetProperty("payload").GetString()!; provider.Log("db", "q", payload, new Exception("failure")); observed = new { kind, count = provider.Count(), payload = provider.All().Single().Payload }; break;
                    case "invalid-document": var content = row.GetProperty("content").GetString()!; File.WriteAllBytes(path, Convert.FromBase64String(content)); observed = new { kind, content, count = provider.Count() }; break;
                    default: throw new InvalidOperationException(kind);
                }
                AssertJson(row.GetRawText(), observed);
            }
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
    [Fact]
    public void RecordsSurviveReopeningAndRetainUnknownFieldsDuringMutation()
    {
        var path = Path.Combine(Path.GetTempPath(), "laravel-file-reopen-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var clock = new Clock(); var first = new FileFailedJobProvider(path, clock: clock); Assert.False(File.Exists(path)); Assert.Empty(first.All()); first.Log("db", "q", "{\"uuid\":\"persisted\"}", new Exception("failure"));
            var stored = JsonNode.Parse(File.ReadAllText(path))!; stored[0]!["application"] = "retained"; File.WriteAllText(path, stored.ToJsonString());
            var reopened = new FileFailedJobProvider(path, clock: clock); Assert.Contains("failure", reopened.Find("persisted")!.Exception); Assert.False(reopened.Forget("missing")); Assert.Equal("retained", JsonNode.Parse(File.ReadAllText(path))![0]!["application"]!.GetValue<string>());
            Assert.True(reopened.Forget("persisted")); Assert.Empty(reopened.All());
            IFailedJobProvider nullable = reopened; Assert.Null(nullable.Log("db", "q", "{\"uuid\":null}", new Exception("null id"))); Assert.Null(Assert.Single(nullable.All()).Id); Assert.True(nullable.Forget(null));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
    [Fact]
    public void OptionalCacheLockIsResolvedOnlyForMutationsAndReleasedOnFailure()
    {
        var path = Path.Combine(Path.GetTempPath(), "laravel-missing-" + Guid.NewGuid().ToString("N"), "failures.json"); var cache = new CacheRepository(new ArrayCacheStore()); var resolutions = 0; var provider = new FileFailedJobProvider(path, lockProviderResolver: () => { resolutions++; return cache; });
        Assert.Equal(0, provider.Count()); Assert.Null(provider.Find("missing")); Assert.Empty(provider.Ids()); Assert.Empty(provider.All()); Assert.Equal(0, resolutions);
        Assert.Throws<DirectoryNotFoundException>(() => provider.Flush()); Assert.Equal(1, resolutions); var lease = cache.Store.Lock("laravel-failed-jobs"); Assert.True(lease.Acquire()); lease.Release();
        Assert.ThrowsAny<JsonException>(() => provider.Log("db", "q", "invalid", new Exception())); Assert.Equal(2, resolutions); Assert.True(lease.Acquire()); lease.Release();
    }
    [Fact]
    public async Task SharedCacheCoordinatesSeparateProvidersWithoutLosingConcurrentWrites()
    {
        var path = Path.Combine(Path.GetTempPath(), "laravel-file-concurrent-" + Guid.NewGuid().ToString("N") + ".json"); var cache = new CacheRepository(new ArrayCacheStore());
        try
        {
            await Task.WhenAll(Enumerable.Range(0, 3).Select(index => Task.Run(() => { var provider = new FileFailedJobProvider(path, lockProviderResolver: () => cache); for (var item = 0; item < 20; item++) provider.Log("db", "q", JsonSerializer.Serialize(new { uuid = index + "-" + item }), new Exception("failure")); })));
            var result = new FileFailedJobProvider(path); Assert.Equal(60, result.Count()); Assert.Equal(60, result.Ids().Distinct().Count());
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
    [Fact]
    public void RegisteredFileProviderRecordsSyncFailuresThroughTheSharedListener()
    {
        var path = Path.Combine(Path.GetTempPath(), "laravel-file-listener-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var provider = new FileFailedJobProvider(path);
            using var root = new ServiceCollection().AddLaravelSyncQueue().AddLaravelFailedJobs(_ => provider).BuildServiceProvider(validateScopes: true); using var scope = root.CreateScope();
            string? observed = null; scope.ServiceProvider.GetRequiredService<LaravelDotnet.Events.EventDispatcher>().Listen<LaravelDotnet.Queue.Events.JobFailed>(failure => observed = failure.Exception.ToString());
            var error = Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<BusDispatcher>().Dispatch(new FailingCommand()));
            var stored = Assert.Single(provider.All()); Assert.Equal("sync", stored.Connection); Assert.Equal("sync", stored.Queue); Assert.Equal(observed, stored.Exception); Assert.Contains(error.Message, stored.Exception);
            using var payload = JsonDocument.Parse(stored.Payload); Assert.Equal(payload.RootElement.GetProperty("uuid").GetString(), stored.Id);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
    public sealed class FailingCommand : Queueable, IShouldQueue { public void Handle() => throw new InvalidOperationException("file listener failure"); }
    private static void AssertJson(string expected, object value) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonSerializer.SerializeToNode(value)), expected + "\n" + JsonSerializer.Serialize(value));
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
}
