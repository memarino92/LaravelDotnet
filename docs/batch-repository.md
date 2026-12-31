# SQLite batch repositories

`SqliteBatchRepository` implements `IBatchRepository`, `IPrunableBatchRepository` and `IBatchLookup` over an open application-owned ADO.NET SQLite connection. Applications choose their SQLite native provider; adding `Microsoft.Data.Sqlite` supplies the standard bundle. The framework itself references `Microsoft.Data.Sqlite.Core`.

```csharp
using LaravelDotnet.Bus;

var repository = new SqliteBatchRepository(connection);
repository.CreateRepository(); // Once, when provisioning the table.
var batch = repository.Store("imports", new Dictionary<string, object?>
{
    ["allowFailures"] = true,
});
repository.IncrementTotalJobs(batch.Id, 3);
var counts = repository.DecrementPendingJobs(batch.Id, "job-1");
var current = batch.Fresh();
```

`Store(name, options)` exposes the repository's metadata insertion directly; [pending dispatch](pending-batches.md) uses this method after configuring jobs and callbacks. New batches have zero counts, no terminal timestamps, and a creation timestamp truncated to Unix seconds. The default ID is a CLR UUIDv7, a time-sortable adaptation of Laravel's ordered UUID. Inject `createId` and `TimeProvider` for deterministic IDs and dates. A configurable table name is quoted as one SQLite identifier. Schema creation is explicit and does not run during lookups.

Register the same instance as `IBatchLookup` to resolve batchable commands. `Find` returns null for a missing ID. `Get` orders IDs descending and optionally selects IDs less than `before`; null, empty and `"0"` cursors are ignored. The default limit is 50, zero returns no rows, and a negative limit removes the limit.

## Atomic counts and lifecycle

`IncrementTotalJobs` increases both total and pending counts and clears `finished_at`. `DecrementPendingJobs` decrements pending and removes that job ID from the failed-ID list. `IncrementFailedJobs` increments the failure count but records each failed ID only once. Retrying a failed job successfully removes its failed ID without reducing the historical failure count. Counts can become negative, following Laravel. Both atomic methods return `UpdatedBatchJobCounts`.

`MarkAsFinished` writes the finish timestamp. `Cancel` writes both cancellation and finish timestamps. `Delete` removes the row. Updates/deletes of missing rows do nothing; atomic methods requiring an existing row throw `KeyNotFoundException` instead of PHP's missing-value/type diagnostics.

Repository-loaded batches expose `Fresh`, `Cancel` and `Delete`. Their current metadata is a snapshot: cancellation changes storage, and `Fresh` reads the new state. A manually constructed batch requires its optional repository argument for storage operations. Fake overrides retain their original in-memory behavior. Captured batch metadata excludes the runtime repository; capture commands by batch ID and resolve the current repository when running them.

## Transactions and pruning

`Transaction(() => result)` commits on success and rolls back on exceptions. Nested calls use savepoints, allowing an inner failure to roll back independently when caught. `RollBack` aborts the entire repository transaction, including nested work. Operations after an explicit rollback within that callback are rejected. Transactions belong to this repository; do not wrap its methods in a separate transaction on the same connection.

Atomic counter changes use SQLite transactions and work across independent connections. Use one repository per connection; application code owns connection lifetime. `GetConnection` and `SetConnection` inspect or replace the connection; replacement during an active transaction is rejected.

`Prune(before)` deletes finished rows with a finish time strictly before the boundary. `PruneUnfinished` selects unfinished rows by creation time. `PruneCancelled` selects cancelled rows by creation time. Each deletes in chunks of 1,000 and returns the total deleted count.

## Stored options

The default `PhpBatchOptionsSerializer` persists PHP scalar/array values through the existing PHP serialization codec. It accepts Laravel's SQLite text options and writes binary-safe SQLite blobs. Nested values retain PHP array keys through `PhpValueArray`. Invalid, null or non-array option payloads throw `InvalidDataException`, corresponding to the native batch construction error. PHP object envelopes remain data and do not activate CLR types.

[Named callback references](named-batch-callbacks.md) are accepted by this codec; unnamed CLR delegates are not. `IBatchOptionsSerializer` is the explicit extension point for durable application callback descriptors. Unsupported values fail before insertion; nothing is silently dropped. [Pending batches](pending-batches.md) provide executable callbacks, lifecycle events and automatic queue accounting. `ManagedBatchOptionsSerializer` is an explicit process-local codec for managed callback snapshots.

## Native reference coverage

`batch-repository` executes the real Laravel SQLite repository for counter sequences, pagination, pruning, rollback and malformed option storage. It also executes four unchanged original `BusBatchTest` methods for processed counts, cancellation, deletion and state inspection. The companion `batch-lifecycle` suite executes 18 original SQLite lifecycle methods, including queue additions, callbacks, events and chains. Its remaining source methods are listed explicitly in the fixture. CLR tests cover reopening a database file, nested and explicit rollback, cross-connection counters, pruning across multiple chunks, quoted table names, option validation and captured metadata.

Regenerate/check with `./tools/fixtures.ps1 -Suite batch-repository -Php <pinned-php> [-Check]`. The pinned PHP runtime must enable its bundled PDO SQLite extension (`extension=pdo_sqlite` in `php.ini`). Native malformed-option warnings are recorded in the fixture.
