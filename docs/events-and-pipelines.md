# Events and pipelines

## Pipelines

Register `services.AddSingleton<IPipelineTransaction, AmbientPipelineTransaction>()` and call `pipeline.WithinTransaction()` to run the stages and destination inside a synchronous .NET transaction scope. Participating resources commit on success and roll back on exception. The final callback runs after the scope closes. Supply a name to resolve a keyed `IPipelineTransaction` for a particular connection, or call `WithoutTransaction()` to disable the wrapper.

Use `pipeline.Pipe<AuditStage>((stage, input, next) => stage.Record(input, next, "orders"))` to select a stage method and pass arguments. The pipeline resolves the service when execution reaches that stage. The method's parameter and return types are checked at compile time.

`When(condition, configure)` applies a configuration callback immediately when the condition is true. `Unless` applies it when false. Both accept an optional alternative callback and return the pipeline. For example, `pipeline.When(auditEnabled, p => p.Pipe<AuditStage>())` appends the audit stage only when enabled.

Use `LaravelDotnet.Pipeline.Pipeline.Send(value)` to pass a value through synchronous middleware. `Through` replaces the stages and `Pipe` appends them. Each stage can change the input to the next stage, wrap its result, or return early. `ThenReturn()` uses the final input as the result. `Finally` receives the original input after success, a short circuit, or an exception. To resolve a registered `IPipe<T>` from DI when its turn arrives, pass the provider to `Send` and call `Pipe<TStage>()`. [Laravel pipeline tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Pipeline/PipelineTest.php)

## Events

Conventional `IEventListener<TEvent>` services implementing `IShouldQueue` are queued by `Listen<TEvent, TListener>()`. Register typed durable schemas with `RegisterQueuedListener<TEvent, TListener>(alias)` and resolve handlers in the consuming scope. See [queued event listeners](queued-event-listeners.md) for selection, routing, middleware and failure callbacks.

`DispatchAfterCommitAsync(message)` dispatches an object event after the ambient .NET transaction commits. Capture the returned task inside the transaction and await it after disposing the outer scope. Joined scopes wait for the same commit. Rollback yields an empty response list. With no ambient transaction, listeners run immediately.

To dispatch to a specific method of a registered service, use `events.Listen<AuditLog>("order.created", (log, context) => log.Record(context))` or `events.Listen<OrderCreated, AuditLog>((log, order) => log.Record(order))`. Each registration resolves its service when reached and supplies the method's return value to the dispatcher.

`events.GetListeners("order.created")` returns a snapshot of callbacks in dispatch order. Use `GetListeners<OrderCreated>()` to include typed and interface registrations. `HasWildcardListeners(name)` checks whether a registered wildcard matches the event name.

Use `LaravelDotnet.Events.EventDispatcher` to register an action or a result-returning listener with `Listen`. `Dispatch("user.created", user)` runs exact listeners first, then matching wildcard listeners. Each receives the event name and ordered payload. Returning false stops propagation. `Until` returns the first non-null result. `Push` records a payload for later delivery through `Flush`, and `ForgetPushed` clears buffered registrations. [Laravel dispatcher tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Events/EventsDispatcherTest.php)

For object events, register `Listen<OrderPlaced>(listener)` or listen for an implemented interface. `DispatchEvent(orderPlaced)` passes the same instance to each listener. Concrete listeners run before wildcard listeners and then interface listeners. A wildcard sees the full CLR type name. `UntilEvent` and `Forget<TEvent>` support the same typed registrations.

Wrap a unit of work in `events.Defer(action)` or `await events.DeferAsync(callback)` to deliver events after the callback succeeds. Supply an optional list of exact event names to defer only those events. Each nested scope delivers its own events when it succeeds. Failed scopes discard their pending deliveries.

Register `services.AddLaravelEvents(events => events.Listen<OrderPlaced, OrderListener>())` and add `OrderListener` to dependency injection. The dispatcher is scoped. It resolves each registered `IEventListener<TEvent>` when its turn arrives, honoring the listener's service lifetime. Group registrations in an `IEventSubscriber` and call `events.Subscribe(subscriber)` or `events.Subscribe<RegisteredSubscriber>()`. [Laravel subscriber tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Events/EventsSubscriberTest.php)
