# Pending dispatch

`BusDispatcher.Pending(command)` configures a `Queueable` command before submission. Register `AddLaravelSyncQueue` for the current queue, unique/debounce managers and hidden context.

```csharp
using var pending = bus.Pending(command)
    .OnQueue("imports")
    .WithDelay(5)
    .AfterCommit();
pending.Dispatch();
```

Explicit `Dispatch` and `Dispose` share exactly-once submission state, including skipped or failed attempts. There is no CLR finalizer dispatch. This deterministic lifetime replaces PHP destructor dispatch. The bus result is returned on successful immediate dispatch; repeats return the stored result. Keep the service scope alive through disposal and any deferred work.

`OnConnection`, `OnQueue`, `OnGroup`, `WithDeduplicator`, `AllOnConnection`, `AllOnQueue`, `WithDelay`, `WithoutDelay`, `AfterCommit`, `BeforeCommit` and `Chain` forward to the job and return the builder. `GetJob` returns the same command. `Invoke(method, arguments)` forwards arbitrary public methods and unwraps invocation exceptions. A `dynamic` builder supports the same forwarding. Existing `When` and `Unless` extensions configure conditionally.

`AfterResponse()` registers synchronous dispatch with `IBatchTermination`. The HTTP `UseLaravelDeferredCallbacks()` middleware now drains the default scoped `BatchTermination` after deferred response callbacks. Custom hosts can call `HttpApplicationTermination.TerminateAsync(statusCode)` for the full lifecycle or `BatchTermination.Terminate()` for application callbacks alone. `AfterResponse(false)` restores immediate submission. No timer or process is created.

`BusDispatcher.DispatchAfterResponse(command, handler: null)` exposes the same dispatch boundary directly, including awaited async command results. Ordinary command exceptions are reported through `IQueueExceptionReporter`, or the bus logger when no queue reporter is registered, and later termination callbacks continue. Fatal allocation errors and reporter failures propagate. Generic application termination callbacks retain their own exception behavior; this rescue policy belongs to after-response commands.

`WithoutDispatchingAfterResponses()` executes subsequent after-response submissions immediately under the same reporting policy; `WithDispatchingAfterResponses()` enables deferred submission again. These methods return the dispatcher. Already registered work retains its original handler. As in Laravel, the disabled path ignores an explicit handler and uses normal synchronous resolution.

`IPreparesForDispatch.PrepareForDispatch` runs before unique acquisition. Only a boolean false suppresses dispatch. Unique jobs acquire an owner-aware lease; duplicates emit `UniqueJobSkipped` when an event dispatcher is registered. Submission errors release the acquired lease and propagate the original exception. See [unique locks](unique-job-locks.md).

## Debounce

`[DebounceFor(5, 30)]` supplies debounce delay and optional maximum wait in seconds. A public `DebounceFor` property can override delay using the queue attribute precedence rules. `DebounceId()` or a public property/field chooses the identity suffix; `DisplayName()` is hashed when present. `DebounceVia()` selects an array store or cache repository; null selects the injected store.

The public `DebounceLock` manager replaces the owner on every acquisition. Owner TTL is `max(delay * 10, 300)` seconds. Max-wait tracking uses whole Unix seconds, clears the initial timestamp when the limit is reached, and starts a new window on the next acquisition. Pending dispatch supplies delay only when the job has none, preserving explicit zero. A reached max-wait supplies zero. A job cannot be both debounced and unique.

The handler deletes superseded commands and emits `JobDebounced` before middleware execution. Missing/expired tokens fail open. Current commands clear the max-wait timestamp when execution starts. Owner-aware release preserves newer tokens. This metadata works with the current synchronous queue; durable worker transports remain further work.

## Hidden context

`QueueDispatchContext` holds hidden values scoped to the application service scope. Pending unique dispatch adds store, key and owner values, then clears those three keys in `finally`. The synchronous queue captures a separate `hiddenContext` payload map. After-response and after-commit callbacks carry copies and restore ambient context afterward.

`CacheStoreRegistry` resolves stable names, defaulting to the injected `array` store. Register alternate repositories with `Register(name, repository)` before dispatch. `DefaultStore` controls default lookup; registry names are case-sensitive. An unregistered alternate store cannot be recovered by name after restoration fails. On missing-model restoration, the handler reads payload context and releases only the captured owner; legacy absent/empty owners force-release. Unknown configured store names throw rather than silently selecting another store.

## Reference coverage

`pending-dispatch` executes all 16 original BusPendingDispatchTest methods with their assertions. The original subclass disables destructor dispatch; CLR replay likewise exercises configuration independently. PHP stdClass chain serialization maps to a captured plain CLR object, with snapshot restoration explicitly checked. `debounce-locks` observes 12 native sequences with real ArrayStore and a controlled Carbon clock; owner bytes are normalized to lengths and identity relationships. Additional CLR tests cover lifecycle, failures, duplicate events, deferred context, missing models, stale owners and actual handler supersession. Complete durable workers and the general Laravel Context repository remain further work.
