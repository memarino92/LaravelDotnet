# Queue control middleware

Use the built-in `Skip`, `Release` and `FailOnException` stages with the [queued command middleware pipeline](queued-job-middleware.md).

```csharp
using LaravelDotnet.Queue.Middleware;

command.Through(new object?[]
{
    Skip.When(alreadyProcessed),
    Release.Unless(serviceAvailable, releaseAfter: 30),
    new FailOnException(typeof(InvalidOperationException)),
});
```

## Skip and release

`Skip.When(condition)` bypasses the handler when the condition is true; `Skip.Unless(condition)` bypasses it when false. Skipping returns false from the middleware and allows the queued handler to delete the job normally. It does not mark the job failed or released.

`Release.When(condition, releaseAfter)` releases the job and bypasses the handler when the condition is true. `Release.Unless` reverses the condition. Delay defaults to zero and uses a 64-bit integer. The queued handler preserves released jobs instead of deleting them. The synchronous driver records release state without rescheduling inline.

Both factories accept a bool or `Func<bool>`. Callbacks run once when the factory is called, and the middleware retains that decision. Supplying a factory through `IQueueMiddlewareProvider` evaluates it when the restored job's middleware is built; constructing a stage before enqueue evaluates it at that earlier point.

Public constructors accept the same stored boolean decision: `new Skip()` and `new Release()` pass through by default. A releasing command must implement `IInteractsWithQueue`.

## Fail selected exceptions

```csharp
new FailOnException(typeof(ArgumentException), typeof(TimeoutException));
new FailOnException((error, command) => command is ImportAccounts import && import.IsCritical);
```

Exception-type filters match derived types and snapshot the supplied type array. Every filter type must derive from `Exception`. A predicate receives the original exception and the current command. When the filter matches, the stage manually fails the job with that same exception instance. It always rethrows the original exception afterward, including for unmatched errors; retry behavior remains the queue driver's responsibility.

The stage awaits downstream Task/ValueTask work before deciding whether an exception matches. Successful handler results pass through unchanged without evaluating the predicate. A command that is manually failed must implement `IInteractsWithQueue`.

## Reference coverage

The `queue-control-middleware` fixture runs all 19 original methods from `SkipMiddlewareTest`, `ReleaseMiddlewareTest` and `FailOnExceptionMiddlewareTest`, including every provider/TestWith row (21 original cases). Eight additional native cases verify callback evaluation timing and repeated use of a retained decision. CLR tests cover async exceptions, original exception identity, base-type matching, copied filter arrays, release-delay bounds and live synchronous integration.

Regenerate or check with `./tools/fixtures.ps1 -Suite queue-control-middleware -Php <pinned-php> [-Check]`.
