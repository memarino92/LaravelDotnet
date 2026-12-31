# Batch references and test fakes

Implement `IBatchable` on commands to expose a nullable `BatchId` and `BatchFake? FakeBatch`. The extension methods compose with any command base class.

```csharp
using LaravelDotnet.Bus;

var command = new ImportCommand().WithBatchId("import-42");
Batch? batch = command.Batch(services);
bool stillRunning = command.Batching(services);

sealed class ImportCommand : IBatchable
{
    public string? BatchId { get; set; }
    public BatchFake? FakeBatch { get; set; }
}
```

Register an `IBatchLookup` implementation in the service provider. Each lookup calls `Find` again; a missing result is null. A null, empty or `"0"` ID returns null without resolving services. A nonempty ID requires a provider and a registered lookup. A fake takes precedence over every ID and never resolves the lookup. `Batching` requires an existing batch with neither a finish nor cancellation timestamp.

## Fake batches

```csharp
var (sameCommand, fake) = command.WithFakeBatch(
    id: "test-import", totalJobs: 3, pendingJobs: 3);
fake.Add(new[] { "another-job", "last-job" });
fake.Cancel();
```

`WithBatchId` returns the same command. `WithFakeBatch` returns that command and the installed fake; it leaves `BatchId` unchanged. An empty or `"0"` fake ID generates a GUID. Optional metadata includes the name, counts, failed IDs, options and timestamps. A `TimeProvider` controls initial creation; pass one to `Cancel` for deterministic cancellation. Runtime clocks are not retained in captured command state.

`BatchFake.Add` records jobs and increments only `TotalJobs`. Null adds nothing; collections and dictionaries contribute their values; a scalar is one job. `Fresh` returns the same instance. Success/failure recording and decrement methods are no-ops; `IncrementFailedJobs` returns zero counts. `Delete` sets the fake's deletion flag without cancelling it. These intentionally follow Laravel's fake behavior.

## Metadata and status

`Batch` exposes mutable metadata, `ProcessedJobs`, rounded `Progress`, `Finished`, both `Cancelled`/`Canceled` spellings, `HasFailures`, and callback-presence readers. Progress is zero for nonpositive totals and otherwise follows the native arithmetic without clamping. `AllowsFailures` requires the literal boolean true; callback presence follows PHP truthiness. The string indexer reads options, returning null for missing keys.

`ToArray` and `IArrayable` export native camel-case metadata keys and CLR timestamps. [Batch JSON](batch-json.md) supplies the JSON-ready view through `System.Text.Json` and `IJsonSerializable`. As in Laravel, the export omits `failedJobIds`. Options and input failed IDs are copied when constructed; exported option arrays are copied too. `UpdatedBatchJobCounts.AllJobsHaveRanExactlyOnce` compares pending and failed counts.

This feature supplies references, metadata and fakes. [SQLite repositories](batch-repository.md) provide durable metadata and counters. [Pending batches](pending-batches.md) integrate dispatch, callbacks and queue accounting.

## Skip cancelled batch jobs

Add `new SkipIfBatchCancelled()` from `LaravelDotnet.Queue.Middleware` through `Queueable.Through` or `IQueueMiddlewareProvider`. The stage checks the restored command at execution time. A cancelled batch stops the handler; the normal queue completion path deletes the job. A missing batch, an unbatched command or a finished batch without cancellation continues normally.

`IBatchable` uses the current provider's `IBatchLookup`, with fake precedence. A public parameterless `Batch()` method takes precedence over the interface extension and must return a `Batch` or null. Lookup exceptions propagate unchanged. The stage awaits the next handler, discards its return value and returns null, following Laravel. It does not mark jobs failed or release them.

## Reference coverage

The `batch-job-references` fixture executes all four original `BusBatchableTest` methods with their assertions. Laravel's repository mock returns a string sentinel in one test; the CLR replay substitutes a typed `Batch` sentinel and verifies lookup arguments and reference identity. Additional native cases cover fake lifecycle, status arithmetic, strict option flags and updated counts. CLR tests cover DI, fake precedence, generated IDs and independent captured state.

Verify with `./tools/fixtures.ps1 -Suite batch-job-references -Php <pinned-php> -Check`.

The `queue-batch-cancellation` fixture executes the original `SkipIfBatchCancelledTest` through the native handler and validates its job mock expectations. Native stage cases cover plain/missing/active/finished/cancelled batches and lookup errors. CLR tests cover capture-time/runtime separation, fake precedence, custom methods, async completion and exception identity.
