using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Bus;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Events;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class MissingModelBatchReferenceTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-missing-model-batches.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public async Task MissingModelsKeepBatchAccountingWithoutRestoringTheCommand(string source, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var original = source.StartsWith("test", StringComparison.Ordinal); var success = source is "testBatchJobIsRecordedWhenDeletedDueToMissingModel" or "missing-success-values";
        var batchId = original ? "test-batch-id" : Read(row.GetProperty("batchId")); var uuid = original ? "job-uuid" : row.GetProperty("uuid").GetString();
        var bound = original || row.GetProperty("bound").GetBoolean(); var batchable = original || !success || row.GetProperty("batchable").GetBoolean();
        var repository = new RecordingRepository(); var registrations = new ServiceCollection(); if (bound) registrations.AddSingleton<IBatchRepository>(repository);
        using var services = registrations.BuildServiceProvider(); var handler = new CallQueuedHandler(services); var restorationError = new ModelNotFoundException(typeof(MissingRecord), message: "restore");
        var snapshot = new MissingSnapshot(batchable ? typeof(BatchCommand) : typeof(PlainCommand), restorationError); var job = new PayloadJob(batchId, uuid);
        Exception? error;
        if (success)
        {
            error = await Record.ExceptionAsync(() => handler.CallAsync(job, snapshot).AsTask()); Assert.Null(error);
            var expectedDeleted = original ? row.GetProperty("job").GetProperty("deleted").GetBoolean() : row.GetProperty("deleted").GetBoolean(); Assert.Equal(expectedDeleted, job.IsDeleted); Assert.False(job.HasFailed); Assert.False(job.IsReleased);
            if (original) { Assert.Equal(2, job.PayloadReads); Assert.Equal(3, job.UuidReads); Assert.Equal(1, job.Deletes); }
        }
        else
        {
            var suppliedError = original ? (Exception)new ModelNotFoundException(typeof(MissingRecord), message: "Foo") : new InvalidOperationException("original");
            error = await Record.ExceptionAsync(() => handler.FailedAsync(snapshot, suppliedError, data: new Dictionary<string, object?> { ["batchId"] = batchId }, uuid: uuid).AsTask());
            Assert.Same(restorationError, error); if (repository.Batch.Calls.Count > 0) Assert.Same(suppliedError, repository.Batch.LastError);
            if (!original) Assert.Equal(row.GetProperty("restorationError").GetString(), error!.Message);
        }
        Assert.Equal(1, snapshot.Restores); AssertJson(row.GetProperty("finds"), repository.Finds); AssertJson(row.GetProperty("batchCalls"), repository.Batch.Calls);
    }
    [Fact]
    public async Task MissingRowsSkipAccountingAndAccountingErrorsPropagateBeforeDeletion()
    {
        var repository = new RecordingRepository { Missing = true }; using var services = new ServiceCollection().AddSingleton<IBatchRepository>(repository).BuildServiceProvider();
        var error = new ModelNotFoundException(typeof(MissingRecord)); var snapshot = new MissingSnapshot(typeof(BatchCommand), error); var job = new PayloadJob("batch", "uuid");
        await new CallQueuedHandler(services).CallAsync(job, snapshot); Assert.True(job.IsDeleted); Assert.Empty(repository.Batch.Calls);
        repository.Missing = false; var accounting = new InvalidDataException("accounting"); repository.Batch.Failure = accounting; var second = new PayloadJob("batch", "uuid");
        Assert.Same(accounting, await Record.ExceptionAsync(() => new CallQueuedHandler(services).CallAsync(second, snapshot).AsTask())); Assert.False(second.IsDeleted); Assert.False(second.HasFailed);
    }
    [Fact]
    public async Task InvalidMetadataDoesNotInstantiateARegisteredRepository()
    {
        using var services = new ServiceCollection().AddTransient<IBatchRepository>(_ => throw new Exception("repository resolved")).BuildServiceProvider();
        var job = new PayloadJob(42L, "uuid"); await new CallQueuedHandler(services).CallAsync(job, new MissingSnapshot(typeof(BatchCommand), new ModelNotFoundException(typeof(MissingRecord)))); Assert.True(job.IsDeleted);
    }
    [Fact]
    public void SyncQueueUsesPayloadBatchIdForDeletedMissingModelsAndEmitsNoFailure()
    {
        var repository = new RecordingRepository(); var events = new EventDispatcher(); var failed = new List<JobFailed>(); var processed = new List<QueueJob>(); events.Listen<JobFailed>(failed.Add); events.Listen<JobProcessed>(value => processed.Add(value.Job));
        using var services = new ServiceCollection().AddSingleton<IBatchRepository>(repository).AddSingleton(events).BuildServiceProvider(); var queue = new SyncQueue(services, events: events, serializer: new MissingSerializer());
        queue.Push(new BatchCommand { BatchId = "batch" }); Assert.Empty(failed); var job = Assert.Single(processed); Assert.True(job.IsDeleted); Assert.False(job.HasFailed);
        Assert.Equal(new[] { "batch" }, repository.Finds); var call = Assert.Single(repository.Batch.Calls); Assert.Equal("success", call[0]); Assert.Equal(job.Uuid, call[1]);
    }
    [Fact]
    public async Task FailureAccountingUsesPayloadAndTheOriginalFailureBeforeRethrowingRestoration()
    {
        var repository = new RecordingRepository(); using var services = new ServiceCollection().AddSingleton<IBatchRepository>(repository).BuildServiceProvider(); var job = new PayloadJob("payload-batch", "payload-uuid"); var original = new InvalidOperationException("original"); var restore = new ModelNotFoundException(typeof(MissingRecord));
        Assert.Same(restore, await Record.ExceptionAsync(() => new CallQueuedHandler(services).FailedAsync(new MissingSnapshot(typeof(PlainCommand), restore), original, job).AsTask()));
        Assert.Equal(new[] { "payload-batch" }, repository.Finds); Assert.Same(original, repository.Batch.LastError); Assert.Equal("payload-uuid", Assert.Single(repository.Batch.Calls)[1]); Assert.False(job.HasFailed); Assert.False(job.IsDeleted);
    }
    [Fact]
    public void SyncFailureRecordsTheOriginalErrorOnceWhenFailureRestorationAlsoFails()
    {
        var repository = new RecordingRepository(); var events = new EventDispatcher(); var failed = new List<JobFailed>(); events.Listen<JobFailed>(failed.Add); var serializer = new RepeatedMissingSerializer();
        using var services = new ServiceCollection().AddSingleton<IBatchRepository>(repository).AddSingleton(events).BuildServiceProvider(); var queue = new SyncQueue(services, events: events, serializer: serializer);
        var thrown = Assert.Throws<ModelNotFoundException>(() => queue.Push(new FailureCommand { BatchId = "batch" }));
        Assert.Equal(2, serializer.Errors.Count); Assert.Same(serializer.Errors[1], thrown); Assert.Same(serializer.Errors[0], repository.Batch.LastError); Assert.Same(serializer.Errors[0], Assert.Single(failed).Exception);
        Assert.Single(repository.Batch.Calls); Assert.Single(repository.Finds);
    }
    private static object? Read(JsonElement value) => value.ValueKind switch { JsonValueKind.Null => null, JsonValueKind.String => value.GetString(), JsonValueKind.Number => value.GetInt64(), _ => throw new InvalidOperationException() };
    private static void AssertJson(JsonElement expected, object? actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(actual)), "Expected: " + expected + "\nActual: " + JsonSerializer.Serialize(actual));
    private sealed class MissingRecord { }
    private sealed class PlainCommand { }
    private sealed class FailureCommand : IBatchable { public string? BatchId { get; set; } public BatchFake? FakeBatch { get; set; } }
    private sealed class RepeatedMissingSerializer : IQueueCommandSerializer
    {
        public List<Exception> Errors { get; } = [];
        public IQueueCommandSnapshot Capture(object command) => new RepeatedSnapshot(command.GetType(), Errors);
        private sealed class RepeatedSnapshot(Type type, List<Exception> errors) : IQueueCommandSnapshot
        {
            public Type CommandType => type; public string Body => "missing";
            public object Restore() { var error = new ModelNotFoundException(typeof(MissingRecord), message: "restore-" + (errors.Count + 1)); errors.Add(error); throw error; }
        }
    }

    [DeleteWhenMissingModels] private sealed class BatchCommand : IBatchable { public string? BatchId { get; set; } public BatchFake? FakeBatch { get; set; } public void Handle() => throw new Exception("handler ran"); }
    private sealed class MissingSnapshot(Type type, Exception error) : IQueueCommandSnapshot { public int Restores; public Type CommandType => type; public string Body => "missing"; public object Restore() { Restores++; throw error; } }
    private sealed class MissingSerializer : IQueueCommandSerializer { public IQueueCommandSnapshot Capture(object command) => new MissingSnapshot(command.GetType(), new ModelNotFoundException(typeof(MissingRecord))); }
    private sealed class PayloadJob(object? batchId, string? uuid) : FakeJob
    {
        public int PayloadReads, UuidReads, Deletes;
        public override Dictionary<string, object?> Payload { get { PayloadReads++; return new() { ["deleteWhenMissingModels"] = true, ["data"] = new Dictionary<string, object?> { ["batchId"] = batchId } }; } }
        public override string? Uuid { get { UuidReads++; return uuid; } }
        public override void Delete() { Deletes++; base.Delete(); }
    }
    private sealed class RecordingBatch() : Batch("batch")
    {
        public List<object?[]> Calls { get; } = []; public Exception? LastError, Failure;
        public override void RecordSuccessfulJob(string jobId) { if (Failure is not null) throw Failure; Calls.Add(["success", jobId, null]); }
        public override void RecordFailedJob(string jobId, Exception? error) { LastError = error; Calls.Add(["failure", jobId, error?.Message]); }
    }
    private sealed class RecordingRepository : IBatchRepository
    {
        public List<string> Finds { get; } = []; public RecordingBatch Batch { get; } = new(); public bool Missing;
        public Batch? Find(string batchId) { Finds.Add(batchId); return Missing ? null : Batch; }
        public IReadOnlyList<Batch> Get(int limit = 50, string? before = null) => throw new NotSupportedException(); public Batch Store(string name = "", IReadOnlyDictionary<string, object?>? options = null) => throw new NotSupportedException();
        public void IncrementTotalJobs(string batchId, long amount) => throw new NotSupportedException(); public UpdatedBatchJobCounts DecrementPendingJobs(string batchId, string jobId) => throw new NotSupportedException(); public UpdatedBatchJobCounts IncrementFailedJobs(string batchId, string jobId) => throw new NotSupportedException();
        public void MarkAsFinished(string batchId) => throw new NotSupportedException(); public void Cancel(string batchId) => throw new NotSupportedException(); public void Delete(string batchId) => throw new NotSupportedException(); public T Transaction<T>(Func<T> callback) => throw new NotSupportedException(); public void RollBack() => throw new NotSupportedException();
    }
}
