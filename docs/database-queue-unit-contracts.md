# Database queue unit-contract port status

The four original database queue unit contracts have CLR coverage. The existing .NET queue provides SQLite storage; selector and SQL compilation coverage does not establish broader SQL provider support.

The `database-queue-unit` fixture executes all four original `QueueDatabaseQueueUnitTest` methods without changing their bodies. Production Laravel code creates genuine malformed-payload exceptions, builds the database record with a real SQLite PDO connection, and selects/caches the MySQL 8.0.36 pop-lock strategy through the original strict configured connection/PDO boundaries.

The reference records:

- Invalid UTF-8 in an object or array produces `InvalidPayloadException`, including the job/queue context in its message.
- `payload` is the final field in the database record.
- Repeated pop-lock selection returns `FOR UPDATE SKIP LOCKED` while querying driver/version metadata only once.

Clock/UUID are fixed before native execution. Original exception, key-order and call-count assertions pass before observations are exported; no CLR encoding or non-SQLite behavior is synthesized.

Record construction now uses a shared protected `BuildDatabaseRecord` method with `payload` last. Native record replay checks every field and its order; real SQLite tests verify raw, delayed, bulk and released jobs all use that builder. The focused database queue suite passes 50 cases.

Generated JSON payloads and registered JSON command codecs now reject malformed CLR UTF-16 rather than silently replacing it. `InvalidPayloadException` derives from `ArgumentException`, retains the payload and inner encoding exception, and identifies the job and queue. Object and array cases replay the two native failure categories; the CLR case constructs malformed UTF-16 directly instead of lossily decoding PHP's invalid UTF-8 bytes. PHP byte sequences and CLR text are distinct representations, so PHP's numeric JSON error code and type names are not fabricated in CLR messages.

The shared validation applies to database, Redis, Beanstalkd, SQS and synchronous generated payloads. Valid surrogate pairs and non-ASCII text round-trip. Explicit application string converters own their encoding contract. The in-process managed command snapshot deliberately stores raw UTF-16 as base64 and can preserve unpaired surrogates through valid JSON; that lossless representation remains supported. Raw submission continues to accept application-owned payloads without generated-payload validation.

Reservation now goes through protected `GetNextAvailableJob`, `CreatePopCommand` and cached `GetLockForPopping` methods. The default SQLite path executes a parameterized SELECT in the existing reservation transaction and relies on SQLite transaction locking. Repeated empty and successful pops reuse metadata. Protected driver, configured-version and server-version boundaries let provider adapters supply metadata; configured versions avoid server-version access. The native MySQL cache case replays both return values and verifies each corresponding CLR metadata boundary is read once.

Nineteen additional observations invoke Laravel's actual selector twice, checking strict native metadata call counts. CLR replay covers MySQL, PostgreSQL, MariaDB, Vitess/PlanetScale, SQL Server, SQLite, configured overrides and prerelease/patch version thresholds. Reservation command checks verify identifier quoting, bound values, transaction ownership and provider-specific lock placement. Other queue storage operations remain SQLite-specific; these protected extension points do not turn the queue into a complete MySQL/PostgreSQL/SQL Server backend.

The focused database and encoding run passes 81 tests, including existing native SQLite integration and chained queue-forwarding replay. A fresh NuGet consumer also verifies payload-last records, malformed-command rejection before publication, valid Unicode reservation and metadata caching. Full local/package verification is required before merge.
