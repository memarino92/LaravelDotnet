# Database failed-job storage

`DatabaseFailedJobProvider` and `DatabaseUuidFailedJobProvider` live in `LaravelDotnet.Queue.Failed`. They use SQLite through an open application-owned DbConnection. Provision schema explicitly:

```csharp
var failures = new DatabaseUuidFailedJobProvider(connection);
failures.CreateRepository();
services.AddLaravelSyncQueue();
services.AddLaravelFailedJobs(_ => failures);
```

The connection and its concurrency/lifetime belong to the application. A scoped factory can resolve a scoped connection instead. The provided registration preserves existing IFailedJobProvider registrations. Registered synchronous queues attach one JobFailed listener per queue scope; without a provider, no failed-job persistence is added. Other queue/worker hosts may call Log directly or attach their own listener.

`Log(connection, queue, payload, exception)` stores payload text unchanged, the CLR exception's ToString at failure time and the current UTC timestamp at second precision. Numeric providers return the inserted integer ID. UUID providers read `uuid` from the JSON payload and return it; malformed/missing UUID payload metadata or uniqueness violations surface rather than inventing identifiers. Subsequent CLR rethrows may extend an exception's stack trace, so stored text reflects the failure event's original observation.

`Ids(queue)` and `All` order by descending numeric storage ID. Numeric IDs remain integers; non-integer numeric-provider IDs become PHP-style strings. UUID records expose the payload UUID as FailedJob.Id, hiding the physical numeric ID and uuid column distinction. `Find(id)` returns null when absent and `Forget(id)` reports whether a row was deleted.

`CreateRepository` provisions a standard table with an autoincrement storage ID, metadata columns and an additional unique UUID for the UUID provider. Existing UUID-only tables are supported: the native tests use such a schema, where PHP SQLite treats its quoted missing-id ordering as a constant. The port detects that schema and reproduces the native ordering expression explicitly because Microsoft.Data.Sqlite disables that compatibility behavior.

`Count(connection, queue)` uses Laravel truthiness for filters, so empty strings and string `"0"` do not filter. `Ids(queue)` and `Flush(..., queue)` filter every non-null queue, including empty strings. `Flush(hours, queue)` deletes at or before the relative cutoff when hours is nonzero; zero/null supplies no age condition. Negative and fractional hours follow relative time arithmetic. `Prune(before)` uses a strict earlier-than cutoff and deletes in chunks of 1000 until no rows remain.

SyncJob reports its queue as `sync`, matching the synchronous queue context even when submission selected another queue name. Failure recording stores that context label, the raw payload and original exception. Provider failures propagate from the failure event. This storage feature does not add retry commands, a durable queue transport or a worker loop.

## Reference coverage

The pinned fixture executes 25 original tests with native SQLite: 14 numeric-provider methods and all 11 UUID-provider methods. Assertions run unchanged. Exact native exception string equality is validated before normalizing exception representations for CLR replay. One original test uses JMac doubles to return a Stringable ID and remains explicitly inventoried. A CLR database test covers non-integer ID normalization against real SQLite instead.

Additional CLR tests cover reopening file-backed storage, pruning across multiple chunks, quoted table names and end-to-end synchronous failure recording. The providers currently support SQLite; other database drivers remain further work.
