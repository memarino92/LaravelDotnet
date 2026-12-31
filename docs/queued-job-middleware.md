# Queued command middleware

`SyncQueue` restores captured commands through `CallQueuedHandler`. That handler attaches job context, runs queue middleware, invokes the bus handler and deletes jobs that were neither deleted nor released. Handler and middleware exceptions propagate to the queue driver's lifecycle handling.

```csharp
using LaravelDotnet.Queue;

public sealed class AuditMiddleware(AuditLog log) : IQueueMiddleware
{
    public async ValueTask<object?> HandleAsync(object command, QueueNext next)
    {
        log.Start(command);
        try { return await next(command); }
        finally { log.Finish(command); }
    }
}

var command = new ImportAccounts();
command.Through(typeof(AuditMiddleware));
queue.Push(command);
```

Service-aware stages can implement `IQueueMiddlewareWithServices` to receive the runtime service provider; [overlap prevention](queue-overlap-middleware.md) uses this to resolve shared cache leases without serializing the store.

Middleware types resolve through the driver's service provider, preserving service lifetimes. Instances implementing `IQueueMiddleware` and `QueueMiddleware` delegates are also supported. The `QueueNext` continuation returns `ValueTask<object?>`; await it to wrap the full downstream operation. Task and ValueTask handlers complete before middleware unwinds or the queue emits its processed event. Mapped bus handlers implementing `IInteractsWithQueue` receive the same job context as the command.

Implement `IQueueMiddlewareProvider.GetMiddleware()` to supply job-defined stages, including from a base class. Those stages run before `Queueable.Middleware` entries supplied by `Through`. A public parameterless `Middleware()` method is also accepted, as are public middleware array members on commands without the base class.

The shared pipeline's synchronous `Pipe<object?>` and `IPipe<object?>` stages are supported. Their `next` callback waits for downstream async work and returns its result; use `IQueueMiddleware` for a fully asynchronous pipeline. Middleware can invoke `next` with a replacement command or short-circuit by returning without invoking it.

A successful short-circuit still allows automatic deletion. A stage that releases a job preserves its release state; a stage that fails it preserves the driver's failure behavior. The fake job records a failure without deletion, while a live synchronous failure invokes the failure callback and deletes the job.

[Pending batches and chains](pending-batches.md) integrate successful/failing job accounting and chain continuation after middleware.

Use [batch cancellation](batch-job-references.md#skip-cancelled-batch-jobs) to skip handlers whose batch was cancelled.

Use [exception throttling](queue-exception-throttling.md) to back off repeated failures and reset their budget after success.

Use [queue rate limiting](queue-rate-limits.md) to apply named policies to restored commands.

Use the [built-in queue control stages](queue-control-middleware.md) for conditional skipping, release and manual failure on selected exceptions.

## Unique-job timing

Ordinary `IShouldBeUnique` commands release their lock after middleware unless the job was released. `IShouldBeUniqueUntilProcessing` commands release immediately before the handler runs. If middleware short-circuits or throws before reaching the handler, a finalizer releases that lock unless the job was released. On later attempts, the until-processing lock is released only when a queueable command has a nonempty owner token. The failure callback skips until-processing locks, avoiding a second release after processing has started. Lock acquisition remains part of pending dispatch.

## Direct handler use and remaining contracts

`CallQueuedHandler.CallAsync(job, snapshot)` runs a trusted `IQueueCommandSnapshot` against an existing `QueueJob`, independently of a queue driver. It propagates exceptions; the driver is responsible for failure events and callbacks. It accepts the managed snapshot abstraction rather than untrusted PHP serialized text. `FailedAsync(snapshot, error, job)` restores a fresh command, applies the failure-path unique-lock rule, attaches the optional context and awaits its `Failed` callback.

This ports command restoration, middleware dispatch, mapped-handler context, unique-lock timing and deletion. [Missing-model restoration policies](queue-model-restoration.md) handle deletion or failure before dispatch. [Pending batches](pending-batches.md) integrate batch completion and chain dispatch. Hidden-context cleanup and debounce supersession remain further handler contracts.

## Reference coverage

The `queued-job-middleware` suite runs the three original `CallQueuedHandlerTest` dispatch/middleware methods through Laravel's real handler, dispatcher and pipeline. The three missing-model methods are covered by `queue-missing-models`; the two batch-recording methods are covered by `queue-missing-model-batches`. Additional native sequences cover ordered stages, short-circuits, releases, failures, exceptions and unique-job owner/attempt combinations. The unique-lock adapter records the release boundary while Laravel determines when to call it. CLR tests cover async ordering, mapped context, synchronous pipeline adapters, void results and invalid stages.

Regenerate or check with `./tools/fixtures.ps1 -Suite queued-job-middleware -Php <pinned-php> [-Check]`.
