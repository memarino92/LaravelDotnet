# Database queue

`LaravelDotnet.Queue.DatabaseQueue` provides SQLite named-handler submission, raw-payload persistence, reservation and inspection. Supply an open application-owned DbConnection and optionally a table, default queue, TimeProvider, retryAfter seconds (default 60), and EventDispatcher:

```csharp
var queue = new DatabaseQueue(connection, table: "jobs");
queue.CreateRepository();
var pending = queue.PendingJobs("emails");
var count = queue.TotalSize();
```

`CreateRepository` explicitly provisions the standard jobs columns: id, queue, payload, attempts, reserved_at, available_at and created_at. Connection lifetime and concurrent access belong to the application.

`Size`, `PendingSize`, `DelayedSize` and `ReservedSize` count one queue. Null, empty and string `"0"` select the configured default, following Laravel truthiness. The corresponding `TotalSize`, `TotalPendingSize`, `TotalDelayedSize` and `TotalReservedSize` count across every queue.

Pending means unreserved and available_at less than or equal to the clock's current Unix second. Delayed means unreserved and strictly later. Reserved means any non-null reserved_at, including expired reservations. Inspection does not reclaim or mutate reservations.

`PendingJobs`, `DelayedJobs` and `ReservedJobs` return IReadOnlyList<InspectedJob> for one queue; `AllPendingJobs`, `AllDelayedJobs` and `AllReservedJobs` inspect all queues. No ordering guarantee is added beyond the database query. InspectedJob exposes UUID, queue, display name, stored attempts, full JSON payload and nullable creation time from payload.createdAt. Payload is an independently owned JsonElement. Inspection never instantiates a command. Malformed JSON reports a System.Text.Json error.

`PushRaw(payload, queue)` stores the string unchanged and returns its numeric database ID. It does not validate JSON or raise submission events. `Clear(queue)` removes all jobs on that queue and returns the removed count.

`Push("Mail@Send", data, "emails")` creates a named-handler payload and returns the database ID. `Later(delay, handler, data, queue)` delays availability. Delay accepts numeric seconds, TimeSpan, DateTimeOffset or DateTime (using its CLR timezone semantics). Absolute dates preserve their Unix second in storage; payload/event delay is nonnegative seconds until that date. Numeric negative delays remain negative. Omitting data uses an empty string; explicitly passing null preserves JSON null. `Bulk(handlers, data, queue)` inserts every named handler in one SQL insert and raises no individual submission events, matching Laravel's database bulk path.

`CreatePayloadUsing(callback)` registers shared payload hooks for both SyncQueue and DatabaseQueue in the current asynchronous execution context; passing null clears them. Hooks receive the connection label, resolved queue name and a copied payload dictionary. Their returned fields merge before the final delay field is assigned. UUIDs default to Guid strings; UuidFactory allows deterministic application/test generation. Hook output and job data must be JSON serializable.

An optional EventDispatcher receives JobQueueing before insertion and JobQueued after success. Events expose ConnectionName, the requested Queue (which can be null), Job, RawPayload, Delay and a detached decoded `Payload()` JsonElement. JobQueued also exposes the stored numeric Id. A failed insert does not emit JobQueued. Hook and event errors propagate. This path currently submits immediately; after-commit submission remains further transaction integration.

`Pop(queue)` transactionally selects the oldest eligible ID, increments attempts, sets reserved_at to the current Unix second and returns DatabaseJob. Eligibility means unreserved and due now, or reserved_at at or before now minus retryAfter. Expired reservations are eligible even if available_at is in the future. SQLite transaction locking serializes competing connections; errors propagate rather than silently retrying them. Reservation composes with this library's DatabaseTransactions through savepoints.

DatabaseJob exposes its immutable Record, Id, Attempts, Queue, ConnectionName and unchanged RawBody. Payload decoding is lazy, so raw non-JSON storage can be reserved without parsing. Payload, UUID and backoff access require JSON. `Delete()` removes the row; `Release(seconds)` atomically deletes the reservation and inserts a new unreserved row, retaining payload and attempts while assigning a new ID and availability time. Failed release insertion rolls back its deletion. Like Laravel, releasing an expired worker's job is not guarded by a separate lease owner token.

Set DatabaseQueue.ConnectionName to label returned jobs and failure events. If reservation fails with a recognized concurrency error, the original row remains and no failure event is dispatched. For other reservation errors, the queue attempts to fail/delete the selected job and dispatch JobFailed through its optional EventDispatcher, then rethrows the original error even if failure handling throws. Event listeners can persist the failure using the failed-job providers. CLR database exceptions retain their original types; Laravel's query exception wrapping is not reproduced.

The fixture runs twenty-six unchanged original methods from the pinned QueueDatabaseQueueIntegrationTest with native SQLite and replays their assertions against .NET SQLite, including the single-insert bulk assertion, object metadata precedence, batch ID and bulk delay. Remaining source methods are inventoried in the fixture. Additional checks cover current-second boundaries, queue counts, custom payload preservation, stored attempt precedence, two competing database connections, release rollback, exact retry expiry, submission event ordering and failed-insert events.

See [durable command schemas](durable-queue-commands.md) for object submission, IQueue integration and restoration. Named handlers are stored as strings and are not executed by Pop. Worker execution policy remains further work.
