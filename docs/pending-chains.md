# Pending chains

Resolve `BusDispatcher` from the current service scope after registering `AddLaravelSyncQueue()` (or `AddLaravelBus` with a queue resolver).

```csharp
var bus = services.GetRequiredService<BusDispatcher>();
var pending = bus.Chain(new object[] { firstJob, secondJob })
    .OnConnection("sync")
    .OnQueue("imports")
    .WithDelay(5)
    .Catch((Action<Exception?>)(error => Console.WriteLine(error)));
object? result = pending.Dispatch();
```

Jobs derive from `Queueable`; queued jobs implement `IShouldQueue`. Delegates become `CallQueuedClosure` commands. Pending batches become `ChainedBatch` commands and require [batch services and storage](pending-batches.md). An empty builder supports adding jobs before dispatch; dispatching without a valid head throws `InvalidOperationException`.

`Job`, `Chain`, `Connection`, `Queue`, `Delay` and `FailureCallbacks` expose builder state. `Append` appends a job or iterable, choosing its first job as the head when none exists. `Prepend` makes the first incoming job the head and moves the previous head before the old tail. Preparation removes PHP-falsey entries recursively from arrays and collections, and wraps nested pending batches. `CatchCallbacks` returns a copy of registered callbacks.

`Dispatch` overwrites the head's captured chain and failure callbacks. Truthy connection/queue defaults propagate to subsequent jobs, while the head keeps its own truthy connection/queue. A truthy builder delay supplies the head's delay only when its existing delay is null; an existing zero remains zero. Builder defaults of empty string, string `"0"`, numeric zero or null follow Laravel truthiness. Dispatch returns the bus result.

For a class-based head, construct `new PendingChain(services, typeof(MyJob), tail)` and pass constructor arguments to `Dispatch(...)`. Public optional constructors are supported; constructor exceptions retain their identity. CLR `Type` replaces PHP class-name strings. `DispatchIf` and `DispatchUnless` accept a value or parameterless delegate, evaluate once and return null when dispatch is skipped. Existing `When`/`Unless` extensions configure the builder conditionally.

`bus.DispatchChain(jobs)` immediately dispatches an enumerable; its `params` overload accepts individual commands. Successful jobs advance the chain; failed or released jobs stop it. A failure invokes registered catch callbacks. ChainCatchCallback.Named(name) and ChainCatchCallbackRegistry provide stable names and consuming-scope factories for durable handlers; async handlers are awaited before the job's Failed hook. Jobs can edit their remaining chain with `AppendToChain` and `PrependToChain`. Queued delegates and nested batches use the execution and snapshot contracts described in [pending batches](pending-batches.md).

## Reference coverage

The deterministic `pending-chains` fixture runs nine original configuration methods from pinned `JobChainingTest` without changing their assertions. An additional 36 native observations cover route defaults, zero delays, object/class/delegate heads and conditional dispatch. Only the queue submission boundary is recorded for these observations. Five CLR integration tests cover actual synchronous execution, dynamic edits, failure/release stopping, constructor timing/errors, recursive preparation, and nested batches followed by a delegate.

The separate `worker-chains` fixture runs all 34 additional original integration methods through Laravel's real SQLite queue, dispatcher and daemon. CLR replay executes durable database jobs and synchronous named connections, covering successful chains, explicit deletion, failure/release stopping, routing defaults, falsey removal, dynamic append/prepend and conditional dispatch. Combined with the nine builder methods, Combined coverage now includes all 43 original methods in that class, including dynamic batches, routing, nested batched chains, catch ordering and allowed failures. The original catch-callback case is replayed using a named CLR callback resolved from the consuming DI scope. Registered durable schemas now preserve remaining chains across processes; see [durable commands](durable-queue-commands.md#durable-chains). Managed delegate snapshots and callbacks retain the process-local limitations documented for pending batches.
