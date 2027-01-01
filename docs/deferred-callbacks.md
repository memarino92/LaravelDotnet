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

`DeferredCallbackCompletion` also exposes `AfterResponseAsync(statusCode)`, `AfterJobAsync(attempted)` and `AfterCommandAsync(exitCode, runningInConsole: true)` for hosts managing their own completion boundaries. Console completion runs normal work after exit code zero and only `Always` work after failures. If the host is not running in console mode, command completion consumes all callbacks without invoking them. The CLI host must call this API explicitly. The deferred queue driver and integration of the older `BatchTermination` after-response mechanism remain subsequent work.

`InvokeAsync` runs all callbacks. `InvokeWhenAsync` consumes callbacks whether or not its predicate accepts them. It awaits each accepted callback, reports callback exceptions through the required reporter, then continues. Callbacks added during a pass run in subsequent passes with the same predicate. Predicate or reporter exceptions propagate and stop draining. `OutOfMemoryException` propagates without invoking the reporter.

Duplicate names retain the last registration, in registration order. As in Laravel's collection, name deduplication uses PHP loose string equality: `"1"`, `"01"` and `"1e0"` denote duplicates. Cancellation uses exact name equality. `Count`, indexed reads, `ContainsIndex` and `RemoveAt` first deduplicate. `First` returns the first current registration without deduplicating, matching the native method. Index operations use Laravel's integer callback offsets; registration mutation during invocation follows the current pass's captured offsets.

The `deferred-callbacks` fixture records ten observations from the pinned production `DeferredCallback` and `DeferredCallbackCollection`, including nested work, replacement/cancellation during invocation, duplicate numeric names, failure reporting and predicate failures. CLR tests replay them and add async ordering and identity/access checks.

The `deferred-completion` fixture executes both original `DeferredCallbackTest.php` methods unchanged. A minimal Testbench adapter supplies application/request lifecycle and assertion methods; the production router, bus, sync queue, deferred provider and terminable middleware execute the behavior. Twelve supplemental native vectors cover response, job and command completion policies. CLR replay uses real Kestrel HTTP requests for the original cases, plus actual worker execution, failed HTTP responses, scoped isolation and async callbacks under a blocked synchronization context. The isolated package consumer verifies service registration and response-completion filtering.
