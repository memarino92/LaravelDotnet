# Pending batches, callbacks and chains

`PendingBatch` configures and dispatches batchable commands through the current bus queue connection. Register batch services and an application repository:

```csharp
services.AddLaravelSyncQueue().AddLaravelBatches();
// Register an open, application-owned SqliteConnection for the desired scope.
services.AddSingleton<IBatchOptionsSerializer, ManagedBatchOptionsSerializer>();
services.AddScoped<IBatchRepository>(provider => new SqliteBatchRepository(
    provider.GetRequiredService<SqliteConnection>(),
    serializer: provider.GetRequiredService<IBatchOptionsSerializer>(),
    services: provider));
```

Provision the repository table once with `CreateRepository`. See [repository setup](batch-repository.md). The managed options codec in this example is **process-local**, appropriate for the current in-process queue. Keep its instance alive while reading those batches. Default PHP option storage supports durable scalar/array metadata and [named callback references](named-batch-callbacks.md). Use named references for callbacks that must survive reopening the database.

```csharp
var pending = new PendingBatch(services, new object[] { firstJob, secondJob })
    .WithName("imports")
    .OnQueue("imports")
    .Progress((Action<Batch>)(batch => Console.WriteLine(batch.Progress())))
    .Then((Action<Batch>)(batch => Console.WriteLine("finished")))
    .Catch((Action<Batch, Exception?>)((batch, error) => Console.WriteLine(error)))
    .Finally((Action<Batch>)(batch => Console.WriteLine("all jobs ran")));

Batch batch = pending.Dispatch();
```

`BusDispatcher.Batch(jobs)` constructs the same builder. Commands implement `IBatchable`; normal queue jobs also implement `IInteractsWithQueue` to receive queue context. Initial jobs are filtered using PHP truthiness and copied into `Jobs`. `Add` appends a scalar, collection or iterable while validating each job. Delegates and nested pending batches are accepted. Arrays represent chains of batchable commands. Invalid jobs throw `InvalidOperationException`, corresponding to Laravel's runtime exception.

`Name`, `Jobs` and `Options` expose the builder state. `WithOption` adds custom options. `OnConnection` and `OnQueue` normalize enum/string queue options. `Connection()` and `Queue()` read them. Existing `When`/`Unless` extensions supply conditional configuration.

## Dispatch and completion

`Dispatch` stores metadata, runs before callbacks, assigns batch IDs and adds jobs inside a repository transaction. It increments counts before bulk dispatch. A bulk failure rolls back that work, deletes the stored batch and rethrows. A successful dispatch publishes `BatchDispatched` with the refreshed batch.

`DispatchIf` and `DispatchUnless` accept a truthy value or parameterless delegate and return a batch or null. Conditions are evaluated when called. `DispatchAfterResponse` stores metadata and runs before callbacks immediately, then registers bulk dispatch with `IBatchTermination`. `UseLaravelDeferredCallbacks()` drains the default scoped `BatchTermination` during HTTP completion, after deferred response callbacks. Custom hosts can call `HttpApplicationTermination.TerminateAsync(statusCode)` or drain application callbacks alone with `BatchTermination.Terminate()`. A custom `IBatchTermination` adapter remains responsible for draining its own registrations. There is no background timer.

`Batch.Add` supports adding jobs after dispatch. A batched chain counts every member but submits only its head to the queue. The batch's queue and connection defaults are applied to that head and propagated to later members; a head keeps its own queue when the batch has no queue option.

The queued handler records success only when a command is neither failed nor released. It advances the chain before recording batch success. Failure handling records the failed batch job, invokes chain catch callbacks and then the command's `Failed` callback. [Missing-model restoration accounting](queue-model-restoration.md#batch-accounting-when-restoration-fails) uses payload metadata when a command cannot be restored.

## Callback and event order

Before callbacks run after storage. On success, recording decrements pending jobs, emits `BatchStarted` for the first processed job and runs progress callbacks. Zero pending jobs marks storage finished, emits `BatchFinished`, then runs success callbacks. Finally callbacks run when pending and failed counts are equal.

On the first failure, a batch that does not allow failures is cancelled and emits `BatchCanceled`. Allowed failures run progress callbacks and registered failure callbacks. Catch callbacks run only for the first failure. Finally callbacks use the same pending/failed equality condition. Allowing failures does not automatically mark a failed batch finished.

`Before`, `Progress`, `Then`, `Catch` and `Finally` register delegates and return the builder. Accessor methods return their ordered callbacks. `AllowFailures()` or `AllowFailures(true)` enables tolerance; false disables it. Passing a delegate or array of delegates enables tolerance and registers each valid delegate as a failure callback. Other array entries are ignored. Callback accessors return array copies.

Callbacks can accept zero arguments, a batch, or a batch and nullable exception. Task/ValueTask results are awaited before proceeding. The synchronous callback boundary avoids capturing the caller's synchronization context. Callback failures are reported through an optional `IQueueExceptionReporter` and do not prevent later callbacks; reporter failures propagate.

Events are in `LaravelDotnet.Bus.Events` and use the existing `EventDispatcher`. `BatchStarted` contains the original batch snapshot; terminal events and callbacks read current storage. Recording methods do not mutate the original metadata object.

## Chains and queued delegates

`Queueable.Chain(jobs)`, `AppendToChain(jobs)` and `PrependToChain(jobs)` capture independent command snapshots. `Chained` exposes those snapshots and `ChainCatchCallbacks` holds failure delegates. `DispatchNextJobInChain(services)` restores the next command, transfers the remainder and catch callbacks, and applies chain defaults only when that command's own queue/connection is falsey. Snapshots retain the values present when chained, including when the original command is later changed.

`CallQueuedClosure` wraps a managed delegate as a batchable queued command. It resolves typed dependencies from services and supplies itself to a parameter named `job` or a compatible command-context parameter. `OnFailure` appends failure delegates. `WithName`/`Name` add a prefix to its CLR method-based closure display name. Missing-model deletion defaults to true.

`ChainedBatch` wraps a pending batch inside a chain. It dispatches the nested batch and attaches the chain remainder to its final callback; cancelled nested batches do not resume that remainder. Nested batch jobs and their wrapper are accounted for in their respective batches. RegisteredQueueCommandCodec includes a durable wrapper schema; named callback and continuation state survives process restart with the default batch options codec. See [durable batches](durable-queue-commands.md#durable-batches).

## Managed callback storage

For durable handler identity, use [named batch callbacks](named-batch-callbacks.md) with the default codec. The managed codec below remains an explicit choice for captured delegates.

`ManagedBatchOptionsSerializer` stores independent managed snapshots under opaque tokens. Tokens cease to work after disposal or a process restart; decoding an unavailable token throws `InvalidDataException`. The codec retains snapshots until disposed. It never presents those tokens as durable PHP serialization.

Callback capture follows `QueueCommandSerializer`: constructors are not called, captured values are copied and runtime resources are rejected. A C# compiler closure can contain unrelated captured fields; avoid capturing service providers, database connections or other runtime resources in callback targets. Static callbacks or small explicit state objects make ownership clear. Runtime services attached to a batch/repository are excluded from capture.

## Reference coverage

`pending-batches` executes all 19 original `BusPendingBatchTest` methods with their assertions and mock expectations. CLR callable delegates stand in for PHP function names and callable arrays. An additional valid-job case reaches dispatch failure and verifies storage cleanup; the original cleanup test throws earlier during non-batchable job validation.

`batch-dispatch` runs the native batch, SQLite repository and queue fake to observe success/failure callback and event order, chain routing and chain snapshot edits. The chain-next dispatch boundary records the selected command while Laravel performs restoration and option propagation. CLR integration tests cover sync queue execution, nested batches, queued delegates, release/failure accounting, after-response termination, cleanup, async callbacks and reporting.

Regenerate/check both suites with `./tools/fixtures.ps1 -Suite <name> -Php <pinned-php> [-Check]`. PDO SQLite must be enabled for `batch-dispatch`.

[Batch JSON](batch-json.md) exports metadata and callback keys without invoking handlers or exposing captured delegate state.

The `batch-lifecycle` fixture executes 18 original SQLite-backed `BusBatchTest` methods. It bootstraps the database/container boundary, preserves native callback logic and validates every queue mock argument and call count. The CLR replay compares the original assertion results, bulk job shapes, final stored rows and callback counts, including event batch identity and exception identity. Carbon timestamp type assertions map to `DateTimeOffset`; PHP serialized chain equality maps to independent CLR command snapshots. The legacy empty PHP bulk-data argument is implicit in `IQueue.Bulk`.

Three source methods remain outside this suite: the pending-chain facade smoke test and the two PostgreSQL option-storage methods. Their names are recorded in the fixture's `remainingMethods` inventory.

`worker-chains` also executes all 34 original JobChainingTest integration methods with the real Laravel database queue and daemon. CLR workers replay the ten batch cases, including dynamic additions, alternate queues, nested batched chains and allowed/disallowed failures. Combined with the nine original builder methods, all 43 methods in that class are covered. Package verification persists continuation state in one child process and resumes it in another.
