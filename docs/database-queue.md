# Database queue

`LaravelDotnet.Queue.DatabaseQueue` currently provides SQLite queue inspection. Supply an open application-owned DbConnection and optionally a table, default queue and TimeProvider:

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

The fixture runs ten unchanged original methods from the pinned QueueDatabaseQueueIntegrationTest with native SQLite and replays their assertions against .NET SQLite. Remaining source methods are inventoried in the fixture. Additional checks cover current-second boundaries, queue counts, custom payload preservation and stored attempt precedence.

Submission, transactional reservation, command codecs and worker execution are subsequent port work. This inspection API does not yet implement IQueue or promise durable CLR command serialization.
