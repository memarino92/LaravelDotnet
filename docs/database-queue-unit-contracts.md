# Database queue unit-contract port status

The remaining database queue unit contracts are in progress. The existing .NET queue provides SQLite storage; this reference capture does not claim broader SQL provider support or completed CLR replay.

The `database-queue-unit` fixture executes all four original `QueueDatabaseQueueUnitTest` methods without changing their bodies. Production Laravel code creates genuine malformed-payload exceptions, builds the database record with a real SQLite PDO connection, and selects/caches the MySQL 8.0.36 pop-lock strategy through the original strict configured connection/PDO boundaries.

The reference records:

- Invalid UTF-8 in an object or array produces `InvalidPayloadException`, including the job/queue context in its message.
- `payload` is the final field in the database record.
- Repeated pop-lock selection returns `FOR UPDATE SKIP LOCKED` while querying driver/version metadata only once.

Clock/UUID are fixed before native execution. Original exception, key-order and call-count assertions pass before observations are exported; no CLR encoding or non-SQLite behavior is synthesized.

Further work must define the faithful .NET text/byte representation for malformed payloads, align record construction, and connect cached lock selection to supported database provider behavior. CLR replay and real storage/package checks remain necessary before merge.
