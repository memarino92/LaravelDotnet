using System.Text.Json;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class QueueMissingModelsTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-missing-models.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task RestorationAndPayloadPoliciesMatchLaravel(string source, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var events = new EventDispatcher(); using var services = new ServiceCollection().AddSingleton(events).BuildServiceProvider();
        if (source == "payload-policy-values")
        {
            object? observed = null; events.Listen<JobProcessing>(value => observed = value.Job.Payload["deleteWhenMissingModels"]);
            var type = typeof(QueueMissingModelsTests).GetNestedType(row.GetProperty("class").GetString()!, System.Reflection.BindingFlags.NonPublic)!;
            new SyncQueue(services, events: events).Push(Activator.CreateInstance(type, nonPublic: true)!);
            Assert.Equal(row.GetProperty("policy").GetBoolean(), observed);
            return;
        }
        var policy = row.TryGetProperty("policy", out var flag) ? Read(flag) : source != "testJobIsMarkedAsFailedIfModelNotFoundExceptionIsThrown";
        var job = new PolicyJob(policy); var error = new ModelNotFoundException(typeof(MissingRecord), [42]);
        await new CallQueuedHandler(services).CallAsync(job, new ThrowingSnapshot(error));
        var state = row.GetProperty("events")[0].GetProperty("state");
        Assert.Equal(state.GetProperty("deleted").GetBoolean(), job.IsDeleted);
        Assert.Equal(state.GetProperty("released").GetBoolean(), job.IsReleased);
        Assert.Equal(state.GetProperty("failed").GetBoolean(), job.HasFailed);
        Assert.Equal(state.GetProperty("error").GetString(), job.FailedWith?.GetType().Name);
        if (job.HasFailed) Assert.Same(error, job.FailedWith);
    }
    [Fact]
    public async Task DeletePolicyDoesNotSwallowMissingModelsThrownByAHandler()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var command = new ThrowingCommand(); var job = new PolicyJob(true);
        var error = await Assert.ThrowsAsync<ModelNotFoundException>(() => new CallQueuedHandler(services).CallAsync(job, new QueueCommandSerializer().Capture(command)).AsTask());
        Assert.Equal(typeof(MissingRecord), error.ModelType); Assert.False(job.IsDeleted); Assert.False(job.HasFailed);
    }
    [Fact]
    public async Task UnrelatedRestoreErrorsPropagateEvenWithDeleteEnabled()
    {
        using var services = new ServiceCollection().BuildServiceProvider(); var job = new PolicyJob(true); var error = new InvalidDataException("restore");
        Assert.Same(error, await Assert.ThrowsAsync<InvalidDataException>(() => new CallQueuedHandler(services).CallAsync(job, new ThrowingSnapshot(error)).AsTask()));
        Assert.False(job.IsDeleted); Assert.False(job.HasFailed);
    }
    [Fact]
    public void LiveSyncDeletionEmitsProcessedWithoutFailureForAnAttributePolicy()
    {
        var events = new EventDispatcher(); var processed = new List<QueueJob>(); var failed = new List<JobFailed>();
        events.Listen<JobProcessed>(value => processed.Add(value.Job)); events.Listen<JobFailed>(failed.Add);
        using var services = new ServiceCollection().AddSingleton(events).BuildServiceProvider();
        var queue = new SyncQueue(services, events: events, serializer: new MissingSerializer());
        Assert.Equal(0, queue.Push(new AttributePolicy()));
        var job = Assert.Single(processed); Assert.True(job.IsDeleted); Assert.False(job.HasFailed); Assert.Empty(failed);
    }
    private static object? Read(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null, JsonValueKind.True => true, JsonValueKind.False => false,
        JsonValueKind.Number => value.GetInt64(), JsonValueKind.String => value.GetString(),
        JsonValueKind.Array => value.EnumerateArray().Select(Read).ToArray(), _ => throw new InvalidOperationException(),
    };
    private sealed class PolicyJob(object? policy) : FakeJob { public override Dictionary<string, object?> Payload => new() { ["deleteWhenMissingModels"] = policy }; }
    private sealed class ThrowingSnapshot(Exception error) : IQueueCommandSnapshot { public Type CommandType => typeof(AttributePolicy); public string Body => "test"; public object Restore() => throw error; }
    private sealed class MissingSerializer : IQueueCommandSerializer { public IQueueCommandSnapshot Capture(object command) => new ThrowingSnapshot(new ModelNotFoundException(typeof(MissingRecord))); }
    private sealed class MissingRecord { }
    private sealed class ThrowingCommand { public void Handle() => throw new ModelNotFoundException(typeof(MissingRecord)); }
    [DeleteWhenMissingModels] private class AttributePolicy { public void Handle() { } }
    private sealed class InheritedPolicy : AttributePolicy { }
    private sealed class ChildPropertyPolicy : AttributePolicy { public bool DeleteWhenMissingModels => false; }
    [DeleteWhenMissingModels] private sealed class OwnPropertyPolicy { public bool DeleteWhenMissingModels => false; public void Handle() { } }
    private sealed class PropertyPolicy { public bool DeleteWhenMissingModels => true; public void Handle() { } }
    private sealed class NoPolicy { public void Handle() { } }
}
