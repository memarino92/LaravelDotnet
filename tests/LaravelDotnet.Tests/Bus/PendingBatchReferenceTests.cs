using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Bus;
using LaravelDotnet.Bus.Events;
using LaravelDotnet.Events;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Bus;

public sealed class PendingBatchReferenceTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "pending-batches.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void PendingBatchesMatchOriginalLaravelTests(string source, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement; var assertions = new List<object?>();
        var repository = new RecordingRepository(); var events = new EventDispatcher(); var dispatched = 0; events.Listen<BatchDispatched>(_ => { dispatched++; });
        using var services = new ServiceCollection().AddSingleton<IBatchRepository>(repository).AddSingleton(events).BuildServiceProvider();
        PendingBatch New() => new(services, [new Command()]);
        void Same(object? expected, object? actual) { if (expected is PendingBatch) Assert.Same(expected, actual); else Assert.Equal(expected, actual); assertions.Add(new object?[] { "same", actual is PendingBatch ? "pending-batch" : actual }); }
        void Empty(Delegate[] value) { Assert.Empty(value); assertions.Add(new object?[] { "empty", true }); }
        void Instance(Batch? value) { Assert.NotNull(value); assertions.Add(new object?[] { "instance", "batch" }); }
        static Delegate Closure() => (Func<bool>)(() => true);
        static Delegate Callable() => (Func<string, int>)(text => text.Length);
        var failure = Record.Exception(() =>
        {
            switch (source)
            {
                case "test_pending_batch_may_be_configured_and_dispatched":
                {
                    var pending = New().Before((Action)(() => { })).Progress((Action)(() => { })).Then((Action)(() => { })).Catch((Action)(() => { })).AllowFailures().OnConnection("test-connection").OnQueue("test-queue").WithOption("extra-option", 123);
                    Same("test-connection", pending.Connection()); Same("test-queue", pending.Queue()); Same(1, pending.BeforeCallbacks().Length); Same(1, pending.ProgressCallbacks().Length); Same(1, pending.ThenCallbacks().Length); Same(1, pending.CatchCallbacks().Length); Same(true, pending.Options.ContainsKey("extra-option")); Same(123, pending.Options["extra-option"]);
                    pending.Dispatch(); Same(1, dispatched); break;
                }
                case "test_batch_is_deleted_from_storage_if_exception_thrown_during_batching": _ = new PendingBatch(services, [new object()]); break;
                case "test_batch_is_dispatched_when_dispatchif_is_true": Instance(New().DispatchIf(true)); Same(1, dispatched); break;
                case "test_batch_is_not_dispatched_when_dispatchif_is_false": Same(null, New().DispatchIf(false)); Same(0, dispatched); break;
                case "test_batch_is_dispatched_when_dispatchunless_is_false": Instance(New().DispatchUnless(false)); Same(1, dispatched); break;
                case "test_batch_is_not_dispatched_when_dispatchunless_is_true": Same(null, New().DispatchUnless(true)); Same(0, dispatched); break;
                case "test_batch_before_event_is_called":
                {
                    var called = false; var pending = New().Before((Action)(() => called = true)).OnConnection("test-connection").OnQueue("test-queue"); pending.Dispatch(); Same(true, called); Same(1, dispatched); break;
                }
                case "test_it_throws_exception_if_batched_job_is_not_batchable": _ = new PendingBatch(services, [new object()]); break;
                case "test_it_throws_an_exception_if_batched_job_contains_batch_with_nonbatchable_job": _ = new PendingBatch(services, [new PendingBatch(services, [new Command(), new object()])]); break;
                case "test_it_can_batch_a_closure": _ = new PendingBatch(services, [(Action)(() => { })]); break;
                case "test_allow_failures_with_boolean_true_enables_failure_tolerance":
                case "test_allow_failures_with_boolean_false_disables_failure_tolerance":
                {
                    var enabled = source.Contains("boolean_true", StringComparison.Ordinal); var pending = New(); Same(pending, pending.AllowFailures(enabled)); Same(enabled, pending.Options["allowFailures"]); Empty(pending.FailureCallbacks()); break;
                }
                case "test_allow_failures_with_single_closure_registers_callback":
                case "test_allow_failures_with_single_callable_registers_callback":
                {
                    var pending = New(); Same(pending, pending.AllowFailures(source.Contains("single_closure", StringComparison.Ordinal) ? Closure() : Callable())); Same(true, pending.Options["allowFailures"]); Same(1, pending.FailureCallbacks().Length); break;
                }
                case "test_allow_failures_with_array_of_callables_registers_multiple_callbacks":
                {
                    var pending = New(); Same(pending, pending.AllowFailures(new object?[] { Closure(), Callable(), (Func<Delegate[]>)pending.FailureCallbacks, Callable() })); Same(true, pending.Options["allowFailures"]); Same(4, pending.FailureCallbacks().Length); break;
                }
                case "test_allow_failures_registers_only_valid_callbacks":
                {
                    var pending = New(); Same(pending, pending.AllowFailures(new object?[] { Closure(), Callable(), (Func<Delegate[]>)pending.FailureCallbacks, "invalid_function_name", 123, null, Array.Empty<object>(), new object() })); Same(true, pending.Options["allowFailures"]); Same(3, pending.FailureCallbacks().Length); break;
                }
                case "test_allow_failures_with_empty_array_enables_tolerance_without_callbacks":
                {
                    var pending = New(); Same(pending, pending.AllowFailures(Array.Empty<object>())); Same(true, pending.Options["allowFailures"]); Empty(pending.FailureCallbacks()); break;
                }
                case "test_allow_failures_is_chainable":
                {
                    var pending = New(); foreach (var option in new object?[] { true, false, Closure(), Callable(), new object?[] { Closure(), Callable() }, Array.Empty<object>() }) Same(pending, pending.AllowFailures(option)); break;
                }
                case "test_failure_callbacks_accessor_returns_registered_callbacks":
                {
                    var pending = New(); Empty(pending.FailureCallbacks()); pending.AllowFailures(Closure()); Same(1, pending.FailureCallbacks().Length);
                    var fresh = New(); fresh.AllowFailures(new object?[] { Callable(), (Func<Delegate[]>)fresh.FailureCallbacks }); Same(2, fresh.FailureCallbacks().Length);
                    var another = New(); another.AllowFailures(new object?[] { Closure(), Callable(), 123, "invalid_function" }); Same(2, another.FailureCallbacks().Length); break;
                }
                case "cleanup-after-add-failure": repository.ThrowOnAdd = true; New().Dispatch(); break;
                default: throw new InvalidOperationException("Unhandled native pending batch method.");
            }
        });
        if (source == "cleanup-after-add-failure") Assert.Equal(row.GetProperty("error").GetString(), Assert.IsType<InvalidOperationException>(failure).Message);
        else
        {
            Assert.Equal(row.GetProperty("error").GetString(), failure is null ? null : failure is InvalidOperationException ? "RuntimeException" : failure.GetType().Name);
            AssertJson(row.GetProperty("assertions"), assertions);
        }
        AssertJson(row.GetProperty("effects"), repository.Effects);
    }
    private static void AssertJson(JsonElement expected, object? actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(actual)), "Expected: " + expected + "\nActual: " + JsonSerializer.Serialize(actual));
    private sealed class Command : IBatchable { public string? BatchId { get; set; } public BatchFake? FakeBatch { get; set; } }
    private sealed class RecordingBatch(RecordingRepository repository) : Batch("batch")
    {
        public override Batch Add(object? jobs) { Assert.Single(Assert.IsAssignableFrom<IEnumerable<object>>(jobs)); repository.Effects.Add("add"); if (repository.ThrowOnAdd) throw new InvalidOperationException("add failed"); return new Batch("batch"); }
    }
    private sealed class RecordingRepository : IBatchRepository
    {
        public List<string> Effects { get; } = []; public bool ThrowOnAdd;
        public Batch Store(string name = "", IReadOnlyDictionary<string, object?>? options = null) { Effects.Add("store"); return new RecordingBatch(this); }
        public void Delete(string batchId) { Assert.Equal("batch", batchId); Effects.Add("delete"); }
        public IReadOnlyList<Batch> Get(int limit = 50, string? before = null) => throw new NotSupportedException(); public Batch? Find(string batchId) => throw new NotSupportedException();
        public void IncrementTotalJobs(string batchId, long amount) => throw new NotSupportedException(); public UpdatedBatchJobCounts DecrementPendingJobs(string batchId, string jobId) => throw new NotSupportedException(); public UpdatedBatchJobCounts IncrementFailedJobs(string batchId, string jobId) => throw new NotSupportedException();
        public void MarkAsFinished(string batchId) => throw new NotSupportedException(); public void Cancel(string batchId) => throw new NotSupportedException(); public T Transaction<T>(Func<T> callback) => throw new NotSupportedException(); public void RollBack() => throw new NotSupportedException();
    }
}
