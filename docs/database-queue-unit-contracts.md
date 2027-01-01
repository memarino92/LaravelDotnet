# Database queue unit-contract port status

The remaining database queue unit contracts are in progress. The existing .NET queue provides SQLite storage; this reference capture does not claim broader SQL provider support or completed CLR replay.

The `database-queue-unit` fixture executes all four original `QueueDatabaseQueueUnitTest` methods without changing their bodies. Production Laravel code creates genuine malformed-payload exceptions, builds the database record with a real SQLite PDO connection, and selects/caches the MySQL 8.0.36 pop-lock strategy through the original strict configured connection/PDO boundaries.

The reference records:

- Invalid UTF-8 in an object or array produces `InvalidPayloadException`, including the job/queue context in its message.
- `payload` is the final field in the database record.
- Repeated pop-lock selection returns `FOR UPDATE SKIP LOCKED` while querying driver/version metadata only once.

Clock/UUID are fixed before native execution. Original exception, key-order and call-count assertions pass before observations are exported; no CLR encoding or non-SQLite behavior is synthesized.

Record construction now uses a shared protected `BuildDatabaseRecord` method with `payload` last. Native record replay checks every field and its order; real SQLite tests verify raw, delayed, bulk and released jobs all use that builder. The focused database queue suite passes 50 cases.

Further work must define the faithful .NET text/byte representation for malformed payloads and connect cached lock selection to supported database provider behavior. Those CLR cases and package verification remain necessary before merge; this feature branch is not ready for its PR yet.
