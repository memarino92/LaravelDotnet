# Failover queues

Configure ordered connections inside the normal queue service scope:

```csharp
services.AddLaravelDatabaseQueue(connectionFactory, codecFactory, name: "database");
services.AddLaravelQueues(options =>
{
    options.AddFailoverConnection("failover", "database", "sync");
    options.DefaultConnection = "failover";
});
```

`FailoverQueue` retries `Push`, `Later` and `PushRaw` in connection order whenever connection resolution or submission throws. Any returned value, including null, completes the operation. When every connection throws, the last exception propagates with its stack preserved. An empty connection list fails with `All failover queue connections failed.`

`Bulk` submits each command separately, honoring its delay attribute/property through the existing queue option rules. A zero delay still selects `Later`. The command and requested queue pass unchanged to every attempt. Custom drivers implement `IQueue`; raw submissions additionally require `IRawQueue`. The SQLite and synchronous drivers expose this interface.

`QueueFailedOver` contains the failed connection name, original command and exception. It fires once when that connection newly fails compared with the previous submission. Continuing failures are suppressed. A successful attempt on the connection clears its failure state, so a later failure emits again. Raw payload attempts update failure state but emit no command event. Listener exceptions propagate, and failure state updates in a finally block. Attempts are serialized per failover instance; configure the queue within an application service scope.

Reads never fail over. `Pop`, size counters, pending/delayed/reserved job inspection, and oldest pending availability always delegate to the first configured connection. Workers must consume each backing queue explicitly to process jobs that landed on later connections. Custom drivers expose `IQueueConsumer` and `IQueueInspection` for those operations. SQLite and synchronous queues expose both; the synchronous driver reports empty storage. SQLite's `CreationTimeOfOldestPendingJob` returns the smallest available-at Unix timestamp among ready, unreserved jobs, matching the native implementation despite its method name.

A submission may reach a driver before it throws. Retrying another connection can therefore produce duplicate execution; use idempotent jobs. A synchronous fallback runs in the submitting process, and a job failure can itself trigger another configured fallback.

The `failover-queues` fixture executes both original methods in the pinned Laravel `FailoverQueueTest` unchanged. Strict manager/submission adapters verify every configured argument, typed argument and call count. Production failover, attribute lookup and event dispatch run. CLR replay checks the original observations and adds recovery, raw payload, connection-resolution, SQLite inspection and scoped service coverage. Package verification repeats durable submission and read delegation through the NuGet artifact.
