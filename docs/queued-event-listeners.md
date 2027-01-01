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

Middleware comes from the consuming listener's `IQueueMiddlewareProvider`, `Middleware(event)` or `Middleware()` method. This allows factories to use current scoped dependencies without persisting those scopes. Middleware wraps the complete asynchronous handler. A public `Failed(event, exception)` method runs on failure and is awaited before the job's failure event; additional parameters must have defaults. It receives a listener resolved in the failure's consuming scope and the restored event.

Unique, debounce and deduplication callback policies are still pending and currently throw before submission. The fixture inventories their native cases, along with remaining mock-based routing/delay and middleware observations. No complete queued-listener parity is claimed.

## Reference verification

The `queued-listeners` fixture runs the original optional-queueing integration method and twelve original `QueuedEventsTest` routing/metadata methods unchanged. Production dispatcher, queued listener and queue fake execute, including original filtering callbacks and assertions. The remaining 21 unit methods are listed in the fixture. CLR tests replay the observations and add scope disposal, durable snapshots, async middleware/failure ordering, named managed execution, clone isolation and delay precedence. Package verification closes a producer and executes its event in a new process with a fresh scope and registry.

The `queue-retry-windows` fixture also runs the original queued-listener attribute method unchanged. Eight methods in that class are now replayed; the mail and notification wrapper cases remain pending.
