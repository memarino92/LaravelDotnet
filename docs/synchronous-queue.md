# Synchronous queue

`services.AddLaravelSyncQueue()` registers a scoped `SyncQueue`, the `sync` keyed `IQueue` connection, a command serializer, ambient transaction callbacks, events and cache-backed unique-lock cleanup. It supplies the bus's default queue resolver when no resolver was configured. Explicit queue connections and existing services are retained.

```csharp
using LaravelDotnet.Bus;
using LaravelDotnet.Queue;

builder.Services.AddLaravelSyncQueue();

public sealed class SendReceipt : Queueable, IShouldQueue, IInteractsWithQueue
{
    public int OrderId { get; init; }
    public QueueJob? Job { get; set; }
    public void Handle(ReceiptService receipts) => receipts.Send(OrderId);
}

// Resolve the bus in the current application scope.
bus.Dispatch(new SendReceipt { OrderId = 42 });
```

The sync connection runs the job before returning 0. `Later` also executes immediately, matching Laravel's sync driver. Task/ValueTask handlers and failure callbacks complete before returning; the queue temporarily clears a caller synchronization context while invoking/awaiting the handler and restores it afterward. Queue counts are always zero, pending/delayed/reserved collections are empty, and Pop/PushRaw return null.

For a class-based handler, call `queue.PushHandler<Handler>(data, queueName)`. Its public `Fire(QueueJob, data)` method receives the job and decoded payload; an optional method name selects another entry point. Constructor services resolve from DI. Object commands use the bus's mapped or self-handling methods. Bulk executes each item in order. `PushOn` and `LaterOn` select the requested queue for payload hooks; the executing sync job's Queue remains `"sync"`.

## Job state and events

Implement `IInteractsWithQueue` to receive the executing `QueueJob`. It exposes Payload, RawBody, ConnectionName, Attempts (1), Id (empty for sync jobs), and deleted/released/failed flags. Delete marks completion, Release marks release without rescheduling a sync job, and Fail deletes, calls the failure callback and emits JobFailed. Manual failures use ManuallyFailedException in that event. Failure callbacks on commands receive the exception; class-based handler callbacks can receive data, exception, UUID and job. A fresh command snapshot is restored for a failure callback, with its job context attached.

Queue lifecycle events are `JobProcessing`, `JobProcessed`, `JobExceptionOccurred`, `JobFailed` and `JobAttempted` in `LaravelDotnet.Queue.Events`. Processed/attempted events carry rounded elapsed milliseconds. Attempted.Successful checks both failure state and the absence of an unhandled exception. Callback/listener exceptions follow Laravel's ordering and propagate. A failing failure callback still emits JobFailed. An already deleted job is marked failed without calling its failure callback again.

`AddLaravelSyncQueue` uses the registered EventDispatcher for all lifecycle events. When constructing the driver directly, the optional events argument controls processing/processed/exception/attempted notifications; failure notifications resolve the global EventDispatcher service. Register event listeners with the existing [event APIs](events-and-pipelines.md).

## Managed command snapshots and payload hooks

The default `QueueCommandSerializer` captures fields without invoking constructors. It preserves private/readonly state, arrays, repeated references, cycles and captured delegates. Each restore produces an independent command graph. Fields marked NonSerialized and QueueJob context fields are omitted. Runtime resources such as streams, tasks, native handles and service providers cannot be captured. Inject services into handlers instead of storing them in command state. `IQueueCommandSerializer` and `IQueueCommandSnapshot` allow an application-specific capture/restore format.

Command bodies use a managed graph description and CLR type names, rather than PHP serialize. Snapshot restore is in-process and does not activate types from arbitrary JSON. Persistent transports are a separate driver concern. Payload data remains ordinary JSON values; Payload returns a copied decoded map.

`SyncQueue.CreatePayloadUsing(callback)` appends a payload hook; passing null clears hooks in the current execution flow. Hooks run in registration order with connection, requested queue and a payload copy. Their top-level returned fields merge into the payload. Hook data can include extra values consumed through `Job.Payload["data"]`. Hooks run before command capture, so deliberate mutations of the input command are included; executing the restored command does not mutate the input. Command name/body are restored after hook merging, matching Laravel's object payload behavior.

## Transaction callbacks and unique cleanup

A command with AfterCommit true or `IShouldQueueAfterCommit` defers when transaction callbacks are available. Explicit AfterCommit false overrides the interface and driver defaults. Queueable offers `AfterCommitDispatch` and `BeforeCommitDispatch`. Constructor option dispatchAfterCommit enables the default for all pushes. Without a transaction callback provider, execution remains immediate.

The default `QueueTransactions` observes ambient System.Transactions scopes. Joined scopes wait for the outermost commit. Rollbacks discard execution, and callbacks run with the completed ambient transaction suppressed. Await `QueueTransactions.Completion` after disposing the transaction scope to observe deferred failures. Keep the application DI scope alive until deferred callbacks finish. Custom database transaction managers can implement `IQueueTransactions`.

`IShouldBeUnique` jobs register rollback cleanup. Whether a Queueable job owns a lock is captured when registering that cleanup. The default cleanup uses the existing array cache, respects owner tokens, and supports UniqueId, DisplayName and UniqueVia members. Applications can replace `IUniqueJobLock`. This releases existing unique locks; automatic acquisition/pending-dispatch deduplication is a subsequent bus feature.

Durable workers, retry scheduling, chains/batches, model restoration and the remaining advanced queue payload policies are subsequent features.

## Reference coverage

The `sync-queue` fixture runs all nine original QueueSyncQueueTest methods with the real pinned Laravel queue/job/event implementations. Recording transaction expectations replace only the original test mock boundary. Additional cases check job state transitions, listener/callback exceptions and after-commit precedence. CLR tests cover full-state snapshots, async completion, nested transactions, rollback ownership, payload mutations and service registration. Regenerate/check with `./tools/fixtures.ps1 -Suite sync-queue -Php <pinned-php> [-Check]`.

Commands implementing `IInteractsWithQueue` can use the [job interaction extensions](queue-interactions.md) to release, delete or manually fail their current job, and can test those operations with a fake context.
