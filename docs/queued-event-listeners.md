# Queued event listeners

Implement `IShouldQueue` on an `IEventListener<TEvent>` and register its conventional handler with `Listen<TEvent, TListener>()`:

```csharp
services.AddScoped<NotifyOrders>();
services.AddLaravelDatabaseQueue(connectionFactory, _ =>
    new RegisteredQueueCommandCodec()
        .RegisterQueuedListener<OrderPlaced, NotifyOrders>("orders.notify.v1"));
services.AddLaravelEvents(events => events.Listen<OrderPlaced, NotifyOrders>());

public sealed class OrderPlaced { public int Id { get; set; } }
public sealed class NotifyOrders : IShouldQueue, IEventListener<OrderPlaced>
{
    public bool ShouldQueue(OrderPlaced message) => message.Id > 0;
    public object? Handle(OrderPlaced message) { /* notify */ return null; }
}
```

`ShouldQueue` is optional and accepts the event or no arguments. A falsey result discards that listener delivery. The dispatcher clones the event before selection, using `ICloneable` when supplied and otherwise a shallow memberwise clone. The transport then captures its command normally. Changes to the original event after durable dispatch do not alter its stored payload. A queued delivery contributes null to event responses, so its queue result does not halt subsequent listeners. A declined delivery does not run inline.

The producer scope resolves the listener to evaluate selection and options. The command stores typed event data and queue options, and resolves the listener again from its consuming scope. Listener instances and service providers are excluded from snapshots and durable bodies. Register listener services with the intended lifetime. Handlers returning Task/ValueTask are awaited; `IInteractsWithQueue.Job` is populated before middleware, handling and failure callbacks.

`RegisterQueuedListener<TEvent, TListener>(alias, options)` explicitly registers the concrete typed command schema. Its alias is the durable dispatch boundary; payload names never activate arbitrary CLR classes. Producers and consumers register the same alias/types. Default JSON uses the event's public state. Supply JSON converters or an application schema for polymorphic/interface events and special model data. Synchronous queues use managed snapshots and need no durable codec.

Named registrations use `Listen<TListener>("event.name")` with `IEventListener<EventContext>`; option methods receive that context. Explicit delegate overloads remain inline callbacks, including delegates that resolve an `IShouldQueue` service.

## Options and execution

`ViaConnection`, `ViaQueue` and `WithDelay` methods take precedence over their corresponding properties/attributes. They can accept the event or no arguments. Queue routes apply to the listener type, including forwarded connection selection. Queue/connection enums use existing framework name conversion. Retry deadlines, tries, maximum exceptions, timeout/failure/crash settings, backoff, missing-model policy, message groups and commit choice propagate to the wrapper. `IShouldQueueAfterCommit` enables after-commit dispatch. `IShouldBeEncrypted` enables command-body encryption when an encrypter is configured. Listener `RetryUntil()` takes precedence over `[RetryFor]`; relative windows use the producer queue clock.

Middleware comes from the consuming listener's `IQueueMiddlewareProvider`, `Middleware(event)` or `Middleware()` method, followed by stages in its public `Middleware` property/field. This allows factories to use current scoped dependencies without persisting those scopes. Middleware wraps the complete asynchronous handler. A public `Failed(event, exception)` method runs on failure and is awaited before the job's failure event; additional parameters must have defaults. It receives a listener resolved in the failure's consuming scope and the restored event.

`Deduplicator(event)` or `Deduplicator()` runs once during dispatch and returns a delegate accepting the transport payload and queue. It takes precedence over `DeduplicationId(string payload, string? queue)`, including when the factory returns null. The fallback method is bound without executing it at dispatch. Deduplication remains metadata for transports that support it; SQLite does not automatically suppress jobs by this value.

Managed queues can capture ordinary delegates and their state. Durable JSON requires the fallback method or a named callback with JSON state:

```csharp
public QueueDeduplicator Deduplicator(OrderPlaced message) =>
    QueueDeduplicators.Named("orders.notify", new { message.Id });

// Register on the consumer; services is the current command scope.
registry.Register("orders.notify", (services, state, payload, queue) =>
    "order:" + state.GetProperty("Id").GetInt32());
```

`AddLaravelBus` supplies `QueueDeduplicatorRegistry` and `IQueueDeduplicatorRegistry` without replacing application registrations. Producers capture the JSON state once; consumers register the same stable name. `GetDeduplicator(services)` binds a restored listener command for transport inspection. `RegisterQueuedListener` persists the binding and excludes the delegate itself. Unnamed delegates are rejected before JSON capture; an application-owned custom codec schema can define a different representation. No payload can select arbitrary CLR listener types.

## Unique listeners

Implement `IShouldBeUnique` to acquire a listener lease before submission. Duplicate events with the same listener and unique ID are skipped while the lease is held. `IShouldBeUniqueUntilProcessing` releases it immediately before handler dispatch; ordinary unique listeners keep it through execution and release on completion or final failure. A release for retry preserves the ordinary lease.

```csharp
[UniqueFor(60)]
public sealed class NotifyOrders : IShouldQueue, IShouldBeUnique, IEventListener<OrderPlaced>
{
    public string UniqueId(OrderPlaced message) => message.Id.ToString();
    public object? Handle(OrderPlaced message) { /* notify */ return null; }
}
```

`UniqueId` and `UniqueFor` methods can accept the event or no arguments. Otherwise public properties/fields and the `UniqueFor` attribute supply their values. The key uses Laravel's `laravel_unique_job:` prefix and xxh128 of the listener display name, followed by the normalized ID. It identifies the listener rather than the generic command wrapper.

An optional `UniqueVia(event)` or `UniqueVia()` method returns a `CacheRepository` or `ArrayCacheStore`; null selects the configured default. It resolves in the current producer/consumer scope and is excluded from durable payloads. Register custom repositories in `CacheStoreRegistry` under a stable name so a model-restoration failure can release the recorded lease without reconstructing the listener command. Array cache leases are process-local, following the existing cache/unique-job contract; separate processes do not share those leases automatically.

Owner tokens and uniqueness flags persist with the command. Completion cannot release a replacement owner's lease after the original expires. Older payloads without uniqueness flags retain their non-unique policy even if the listener type changes. Submission errors and rollback of after-commit submissions release the acquired owner; temporary hidden metadata is restored after dispatch. See [unique job locks](unique-job-locks.md) for the underlying lease behavior.

## Debounced listeners

Apply `[DebounceFor(30)]` to defer a listener while newer events replace its ownership token. Supply `DebounceId(event)` or `DebounceId()` to group events; a public property/field is also supported. Keys use `laravel_debounced_job:`, xxh128 of the listener display name, and the normalized ID. Stored IDs and owners survive typed command restoration.

The debounce duration supplies a delay only when the listener did not choose one. An explicit delay, including zero, takes precedence. `[DebounceFor(30, maxWait: 60)]` starts a maximum-wait window on the first dispatch; a later dispatch at or beyond that window uses zero delay unless the listener selected an explicit delay. The timestamp resets after the limit is reached or the current handler starts.

An optional `DebounceVia(event)` or `DebounceVia()` selects a `CacheRepository` or `ArrayCacheStore` in the current scope. Before execution, superseded jobs emit `JobDebounced` and delete themselves without calling the listener. The newest job runs normally. If the ownership entry has expired or been evicted, execution fails open, matching Laravel. Rolling back an older deferred submission does not erase a newer owner's entry. A listener cannot combine debounce and unique policies; the conflict throws before cache writes or lock acquisition.

Ownership uses the existing cache contract and its TTL (at least 300 seconds). Array stores remain process-local: use the same application store across scopes to coordinate debounced deliveries. Separate processes do not automatically share an array store. The package check verifies stored owner data and latest-event execution across separate producing and consuming scopes within one application.

## Reference verification

The `queued-listeners` fixture runs the original optional-queueing integration method and 30 original `QueuedEventsTest` unit methods unchanged, including all nine uniqueness and five debounce methods. The complementary `queued-listener-callbacks` fixture runs its remaining three original methods using production Dispatcher, QueueFake and SerializableClosure. Together they cover all 33 methods in that pinned unit class. Production dispatcher, queued listener, unique/debounce locks, queue fake and queued handler execute. Strict cache/lock/connection/submission adapters verify configured arguments, predicates, call counts and ordered calls; original assertions run before CLR-name/owner normalization, and native names/keys remain recorded. Native SerializableClosure observations map to managed delegate observations.

CLR tests add scope disposal, durable snapshots, async middleware/failure ordering, named managed execution, clone isolation, duplicate suppression, release boundaries, custom stores, missing-model cleanup, owner fencing, legacy flags, debounce delay/max-wait/eviction and rollback. Package verification closes a producer, executes its unique event in a new process with a fresh scope/registry, and verifies that completing the old job preserves a replacement lease. It also verifies latest-owner debounce behavior across scopes.

The `queue-retry-windows` fixture also runs the original queued-listener attribute method unchanged. Eight methods in that class are now replayed; the mail and notification wrapper cases remain pending.
