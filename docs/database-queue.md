# Database queue

`LaravelDotnet.Queue.DatabaseQueue` provides SQLite raw-payload persistence, reservation and inspection. Supply an open application-owned DbConnection and optionally a table, default queue, TimeProvider, retryAfter seconds (default 60), and EventDispatcher:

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

`Pop(queue)` transactionally selects the oldest eligible ID, increments attempts, sets reserved_at to the current Unix second and returns DatabaseJob. Eligibility means unreserved and due now, or reserved_at at or before now minus retryAfter. Expired reservations are eligible even if available_at is in the future. SQLite transaction locking serializes competing connections; errors propagate rather than silently retrying them. Reservation composes with this library's DatabaseTransactions through savepoints.

DatabaseJob exposes its immutable Record, Id, Attempts, Queue, ConnectionName and unchanged RawBody. Payload decoding is lazy, so raw non-JSON storage can be reserved without parsing. Payload, UUID and backoff access require JSON. `Delete()` removes the row; `Release(seconds)` atomically deletes the reservation and inserts a new unreserved row, retaining payload and attempts while assigning a new ID and availability time. Failed release insertion rolls back its deletion. Like Laravel, releasing an expired worker's job is not guarded by a separate lease owner token.

Set DatabaseQueue.ConnectionName to label returned jobs and failure events. If reservation fails with a recognized concurrency error, the original row remains and no failure event is dispatched. For other reservation errors, the queue attempts to fail/delete the selected job and dispatch JobFailed through its optional EventDispatcher, then rethrows the original error even if failure handling throws. Event listeners can persist the failure using the failed-job providers. CLR database exceptions retain their original types; Laravel's query exception wrapping is not reproduced.

The fixture runs eighteen unchanged original methods from the pinned QueueDatabaseQueueIntegrationTest with native SQLite and replays their assertions against .NET SQLite. Remaining source methods are inventoried in the fixture. Additional checks cover current-second boundaries, queue counts, custom payload preservation, stored attempt precedence, two competing database connections, release rollback and exact retry expiry.

Command submission, codecs and worker execution are subsequent port work. The raw transport does not yet implement IQueue or promise durable CLR command serialization.
