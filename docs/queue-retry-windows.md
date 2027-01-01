# Queue retry windows

`RetryFor` defines how long a job may be retried after its payload is created:

```csharp
[RetryFor(seconds: 30, minutes: 1)]
public sealed class ImportInvoice : IShouldQueue
{
    public void Handle() { /* import the invoice */ }
}
```

Seconds, minutes and hours compose into one signed 64-bit duration. `new RetryForAttribute(minutes: 10).Seconds` returns 600. Attributes are inherited, and a child attribute replaces the inherited value. Arithmetic overflow throws instead of wrapping.

`DatabaseQueue.GetJobExpiration(command)` and `SyncQueue.GetJobExpiration(command)` expose the same calculation used by their payload builders. `NullQueue.GetJobExpiration` also exposes it for direct inspection. A non-null public `RetryUntil` property/field takes precedence. Otherwise, an existing public parameterless `RetryUntil()` method supplies the deadline, including null; a null method result does not fall back to `RetryFor`. If neither supplies a deadline, `RetryFor` adds its duration to the queue's clock. Without the attribute the deadline is null. Explicit DateTime/DateTimeOffset deadlines convert to Unix seconds.

Register a `TimeProvider` to control DI-created queues and workers, or pass `clock` when constructing a queue directly. Database payloads capture the absolute deadline once; later reservations and workers do not restart the window. This also applies when a prepared database payload waits for transaction commit. Sync queues create their payload when they execute, including execution deferred until commit.

A nonzero retry deadline takes precedence over the worker's attempt limit. Before that deadline the worker can retry beyond `MaxTries`. At the exact deadline a job may start, but a thrown exception fails it immediately; after the deadline it fails before handler execution. Existing backoff and failure hooks still apply. A zero duration produces the current Unix timestamp, and a negative duration produces an earlier deadline.

The pinned `queue-retry-windows` fixture executes seven original job/attribute methods and the original queued-listener method in `QueueRetryForAttributeTest` unchanged against production native NullQueue/Carbon and dispatcher behavior. The queued mail and notification wrapper methods remain inventoried for their subsystem ports; their declaration dependencies are pinned in the PHP reference runtime. CLR tests replay all eight methods and add null-method precedence, queue clocks, sync payloads, stored deadlines and real worker retries through expiration. The package consumer verifies the public attribute/calculation and prevents expired execution through the built artifact. See [queued event listeners](queued-event-listeners.md) for listener propagation.
