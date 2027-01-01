# Deferred callbacks

`LaravelDotnet.Support.DeferredCallbackCollection` holds callbacks until an explicit completion boundary. The collection belongs to one request or job scope and is used sequentially; it creates no threads, timers or background processes.

```csharp
var callbacks = new DeferredCallbackCollection(error => logger.LogError(error, "Deferred callback failed."));
callbacks.Defer(() => UpdateMetrics(), name: "metrics");
callbacks.Defer(async () => await SendAuditAsync(), name: "audit", always: true);

// At the response completion boundary:
await callbacks.InvokeWhenAsync(callback => response.StatusCode < 400 || callback.Always);
```

`Defer` accepts `Action` or `Func<ValueTask>` and returns the registered `DeferredCallback`. Use `WithName` to rename it, `RunAlways()` to change its failure policy, or `Forget(name)` to cancel named work. Unnamed callbacks receive unique identifiers.

## Request and job completion

Register `builder.Services.AddLaravelDeferredCallbacks()` and call `app.UseLaravelDeferredCallbacks()` before the endpoints that register callbacks. Inject `DeferredCallbackCollection` into an endpoint or resolve it from `HttpContext.RequestServices`. The middleware uses ASP.NET Core's `Response.OnCompleted` boundary, reads the final response status, and awaits accepted callbacks before the request scope is disposed. Responses below 400 run normal callbacks; failure responses run only `Always` callbacks. Configure exception handling so failed requests produce an HTTP error response. Work still runs in the web process; it is neither durable nor a substitute for a persistent queue.

`AddLaravelQueues` and `AddLaravelSyncQueue` include scoped callback registration. Their queue lifecycle listener drains callbacks after `JobAttempted`, accepting normal work only when the job has neither failed nor thrown. Connections named exactly `sync` and `deferred` skip draining entirely, preserving the enclosing request or command's callbacks. Other connection names follow job completion even when their configured transport is synchronous, matching Laravel's connection-name policy. Workers initialize the listener even when `ProcessAsync` receives an existing job directly. Scoped registrations are isolated between request/job scopes; hosts must create the appropriate service scope when using workers directly.

`DeferredCallbackCompletion` also exposes `AfterResponseAsync(statusCode)`, `AfterJobAsync(attempted)` and `AfterCommandAsync(exitCode, runningInConsole: true)` for hosts managing individual callback completion boundaries. Console completion runs normal work after exit code zero and only `Always` work after failures. If the host is not running in console mode, command completion consumes all callbacks without invoking them. The CLI host must call this API explicitly.

For full HTTP completion, `HttpApplicationTermination.TerminateAsync(statusCode)` publishes `LaravelDotnet.Http.Terminating`, awaits deferred response callbacks, then drains the default scoped `BatchTermination`. The HTTP middleware uses this full lifecycle. Pending jobs configured with `AfterResponse()` and pending batches dispatched with `DispatchAfterResponse()` therefore run at application termination, even after failure responses. Registrations added during application termination run in the same drain. Deferred callbacks registered that late remain pending, matching Laravel's ordering. Generic application callback exceptions propagate; after-response command exceptions use the bus's reporting/rescue policy. Custom `IBatchTermination` adapters must drain their own registrations.

## Deferred queue

`AddLaravelQueues` includes a `deferred` connection and connector. Set `options.DefaultConnection = "deferred"`, route selected jobs to that connection, or resolve it explicitly through `QueueManager.Connection("deferred")`. `DeferredQueue` extends `SyncQueue`, reusing its payloads, serialization, handlers, lifecycle events and transaction rules. `Push` returns the registered `DeferredCallback`; callers using the concrete queue can call `RunAlways()`, `WithName(...)`, or cancel through the collection. A bus dispatch also returns that callback as its result.

Registration holds the original command reference. No payload or managed snapshot is created until the completion callback runs, so mutations before completion affect execution. If `after_commit` is enabled and a transaction is still active at completion, synchronous execution waits for commit and captures the then-current command. Rollback discards the execution. `Later` ignores its delay like Laravel's synchronous queue, bulk submissions register one callback per command, and raw pushes/worker polling do no work. Inspection reports zero jobs: callbacks are scoped memory, not persisted messages.

Use the HTTP middleware or an explicit completion API to drain this connection. Failed completion discards ordinary jobs; opt individual returned callbacks into `RunAlways()` when required. The default connection name `deferred` avoids recursively draining the collection from its own job-attempt event. A differently named connection follows Laravel's connection-name completion policy. This driver starts no processes and offers no durability across crashes or scope disposal.

`InvokeAsync` runs all callbacks. `InvokeWhenAsync` consumes callbacks whether or not its predicate accepts them. It awaits each accepted callback, reports callback exceptions through the required reporter, then continues. Callbacks added during a pass run in subsequent passes with the same predicate. Predicate or reporter exceptions propagate and stop draining. `OutOfMemoryException` propagates without invoking the reporter.

The .NET collection guards against reentrant draining: an invocation made from a running callback returns immediately and leaves the owning drain in control. This defensive extension prevents recursive job-completion events from repeatedly invoking the current callback, including when a deferred connector has a custom connection name. It also resets after failures so a later explicit invocation can retry remaining registrations. The collection still requires sequential scope ownership; this guard does not make concurrent use supported.

Duplicate names retain the last registration, in registration order. As in Laravel's collection, name deduplication uses PHP loose string equality: `"1"`, `"01"` and `"1e0"` denote duplicates. Cancellation uses exact name equality. `Count`, indexed reads, `ContainsIndex` and `RemoveAt` first deduplicate. `First` returns the first current registration without deduplicating, matching the native method. Index operations use Laravel's integer callback offsets; registration mutation during invocation follows the current pass's captured offsets.

The `deferred-callbacks` fixture records ten observations from the pinned production `DeferredCallback` and `DeferredCallbackCollection`, including nested work, replacement/cancellation during invocation, duplicate numeric names, failure reporting and predicate failures. CLR tests replay them and add async ordering and identity/access checks.

The `deferred-completion` fixture executes both original `DeferredCallbackTest.php` methods unchanged. A minimal Testbench adapter supplies application/request lifecycle and assertion methods; the production router, bus, sync queue, deferred provider and terminable middleware execute the behavior. Twelve supplemental native vectors cover response, job and command completion policies. CLR replay uses real Kestrel HTTP requests for the original cases, plus actual worker execution, failed HTTP responses, scoped isolation and async callbacks under a blocked synchronization context. The isolated package consumer verifies service registration and response-completion filtering.

`deferred-queue` adds eight production native connector/queue observations covering late capture, inherited delay/bulk behavior, callback control, commit and rollback. Its capture counter measures native command serialization; CLR replay measures the corresponding managed serializer boundary. These are production observations, not additional original unit-test methods. CLR integration also checks bus routing, nested callbacks, failure reporting and packaged driver execution.

`http-application-termination` executes the pinned native HTTP kernel/application termination methods and bus after-response dispatch, bypassing environment bootstrap constructors. Five lifecycle cases and five dispatch policy cases are replayed in .NET, including real HTTP completion, failures, late registrations and disabled dispatch handler selection. Additional checks cover async command completion, logging fallback, allocation propagation and pending-batch submission. The package consumer verifies the public lifecycle order.
