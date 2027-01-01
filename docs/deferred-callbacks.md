# Deferred callbacks

`LaravelDotnet.Support.DeferredCallbackCollection` holds callbacks until an explicit completion boundary. The collection belongs to one request or job scope and is used sequentially; it creates no threads, timers or background processes.

```csharp
var callbacks = new DeferredCallbackCollection(error => logger.LogError(error, "Deferred callback failed."));
callbacks.Defer(() => UpdateMetrics(), name: "metrics");
callbacks.Defer(async () => await SendAuditAsync(), name: "audit", always: true);

// At the response completion boundary:
await callbacks.InvokeWhenAsync(callback => response.StatusCode < 400 || callback.Always);
```

`Defer` accepts `Action` or `Func<ValueTask>` and returns the registered `DeferredCallback`. Use `WithName` to rename it, `RunAlways()` to change its failure policy, or `Forget(name)` to cancel named work. Unnamed callbacks receive unique identifiers. This initial API requires explicit ownership and invocation; automatic HTTP middleware, queue completion integration and the deferred queue driver are subsequent work.

`InvokeAsync` runs all callbacks. `InvokeWhenAsync` consumes callbacks whether or not its predicate accepts them. It awaits each accepted callback, reports callback exceptions through the required reporter, then continues. Callbacks added during a pass run in subsequent passes with the same predicate. Predicate or reporter exceptions propagate and stop draining. `OutOfMemoryException` propagates without invoking the reporter.

Duplicate names retain the last registration, in registration order. As in Laravel's collection, name deduplication uses PHP loose string equality: `"1"`, `"01"` and `"1e0"` denote duplicates. Cancellation uses exact name equality. `Count`, indexed reads, `ContainsIndex` and `RemoveAt` first deduplicate. `First` returns the first current registration without deduplicating, matching the native method. Index operations use Laravel's integer callback offsets; registration mutation during invocation follows the current pass's captured offsets.

The `deferred-callbacks` fixture records ten observations from the pinned production `DeferredCallback` and `DeferredCallbackCollection`, including nested work, replacement/cancellation during invocation, duplicate numeric names, failure reporting and predicate failures. CLR tests replay them and add async ordering and identity/access checks. These observations do **not** claim coverage of the two HTTP integration methods in `DeferredCallbackTest.php`; those remain part of the completion integration work.
