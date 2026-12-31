# Command bus and queue dispatch

`BusDispatcher` runs commands in the current process or routes `IShouldQueue` commands through an application-provided `IQueue`. Register a scoped dispatcher with ASP.NET Core dependency injection:

```csharp
using LaravelDotnet.Bus;

builder.Services.AddLaravelBus(options =>
    options.Map<PublishPost, PublishPostHandler>());

public sealed record PublishPost(int Id);
public sealed class PublishPostHandler(PostRepository posts)
{
    public object? Handle(PublishPost command) { posts.Publish(command.Id); return null; }
}
```

Resolve `BusDispatcher` in the request scope and call `Dispatch(command)`. `Map` associates an exact command type with a handler type, resolving the handler through DI at dispatch time. `HasCommandHandler` and `GetCommandHandler` expose those registrations. A handler has a public `Handle(command)` or `Invoke(command)` method. Constructor dependencies honor their registered service lifetimes. Mapped methods receive the command plus any optional default arguments.

Without a mapped handler, the command's public `Handle` or `Invoke` method is called and its method dependencies are resolved through DI. Delegates are also accepted. Handler return values pass through unchanged, and handler exceptions propagate without a reflection wrapper. Dispatch is synchronous; a handler returning a Task or ValueTask returns that object to its caller.

`PipeThrough` replaces the dispatcher middleware list with synchronous `Pipe<object?>` stages from the shared [pipeline API](events-and-pipelines.md). Stages can replace the command, wrap the result, or short-circuit execution. A mapped handler is resolved before entering the pipeline, following Laravel's ordering.

## Queued commands

`IShouldQueue` marks a command for queue dispatch when a queue resolver is configured. `Queueable` supplies independent connection, queue and delay options; it does not imply `IShouldQueue`. Set options with `OnConnection`, `OnQueue` and `WithDelay`, or their properties. Connection/queue names are nullable strings. Delays are passed unchanged to the connection: numeric seconds, TimeSpan, absolute dates or other supported delay objects are the connection's responsibility.

```csharp
using LaravelDotnet.Queue;

[Connection("database"), Queue("mail"), Delay(10)]
public sealed class SendReceipt : Queueable, IShouldQueue
{
    public int OrderId { get; init; }
    public void Handle(ReceiptService receipts) => receipts.Send(OrderId);
}

// Register application connections as IQueue services before resolving the bus.
builder.Services.AddLaravelBus(options =>
{
    options.QueueResolver = (services, connection) =>
        services.GetRequiredKeyedService<IQueue>(connection ?? "default");
    options.Routes.Set<SendReceipt>("mail", "database");
});
```

Attributes inherit from parent classes. Explicit non-null Queueable option values take precedence over attributes, followed by queue routes. Other public option properties or fields are also read; `DefaultValueAttribute` identifies a declared default when distinguishing a runtime override from attribute configuration. A property declared on a subclass can override an inherited attribute.

`IQueue` defines Push, Later and Bulk operations. `ICustomQueueable.Queue(connection, command)` can take over enqueueing. `DispatchNow` always runs the handler directly. `DispatchSync` routes a Queueable, marked command to the `sync` connection when a resolver exists; otherwise it runs directly. `DispatchToQueue` explicitly uses the queue resolver and rejects a missing/null connection with Laravel's queue-implementation error. With no resolver, ordinary Dispatch runs marked commands directly.

`Bulk(commands)` reads its source once, immediately executes unmarked commands, and then submits marked commands grouped by resolved connection/queue. It retains Laravel's colon-delimited grouping key, including null/empty and delimiter collisions, and does not apply per-job delays inside bulk groups.

[`QueueRoutes.Set<T>(queue, connection)`](queue-routing.md) registers type routing; exact types precede parent types and interfaces. `All()` returns a snapshot. `Forward(queue, to, connection)` registers queue forwarding. The dispatcher selects the forwarded connection while passing the original queue name to the connection; drivers can apply the final queue name with `ForwardedQueue(queue, connection)`. Explicit connections and registered type routes take precedence over forwarding.

This is the dispatch layer. The [synchronous queue](synchronous-queue.md) supplies immediate execution and job lifecycle state. Durable drivers, workers, retry scheduling, batches, chains and after-response dispatch remain subsequent contracts. No PHP runtime is needed by production applications.

## Reference coverage

`bus-dispatcher` runs all 11 original Laravel dispatcher methods at the pinned framework commit. The exporter uses Laravel's real dispatcher, container, pipeline, queue routes and attribute readers. Recording queue implementations replace the test queue/mock boundaries and verify the original assertions and expected invocations. Additional cases check direct/sync dispatch, resolver errors, middleware, inherited overrides and bulk grouping. CLR tests verify scoped handlers, exception propagation and scoped queue resolution. Regenerate/check with `./tools/fixtures.ps1 -Suite bus-dispatcher -Php <pinned-php> [-Check]`.

The [queueable options guide](queueable-options.md) covers chain-wide routing defaults, delay reset, message groups, deduplicators and middleware metadata.
