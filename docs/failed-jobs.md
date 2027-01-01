# Failed-job storage

Application/CLI hosts can use [failed-job maintenance](failed-job-maintenance.md) for forgetting, filtered flushing and capability-based pruning, or [failed-job retries](failed-job-retries.md) to requeue stored payloads.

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

## File storage

FileFailedJobProvider implements the same IFailedJobProvider interface using a JSON file:

```csharp
services.AddLaravelFailedJobs(_ => new FileFailedJobProvider("storage/failed-jobs.json"));
```

The parent directory must exist. Missing, blank, invalid UTF-8/JSON and non-array documents read as empty; stored array entries must be well-formed failure records for the typed CLR API. Files use Laravel's id, connection, queue, payload, exception, failed_at and failed_at_timestamp fields. Unknown fields on existing records survive mutations. Payload and exception text are retained; timestamps use UTC seconds. IFailedJobProvider.Log and FailedJob.Id permit null IDs, matching the provider contract. Payloads must contain uuid metadata; invalid payloads and filesystem failures propagate.

Records are newest first. The default retention limit is 100 and applies when logging; zero retains none, and negative limits follow PHP array-slice semantics. Reopening a provider reads existing state. Find and Forget use strict ID equality. Count filters exact non-null connection/queue values, including empty strings and "0". Ids(queue) follows Laravel Collection's loose queue comparison. Flush removes records at or before now minus the requested hours; future-dated records can survive a zero/null-hours flush. File pruning also removes records exactly at the cutoff, unlike the database provider's strict earlier-than boundary.

Supply lockProviderResolver: () => cacheRepository to coordinate mutations through the laravel-failed-jobs cache lock: a five-second lease with up to ten seconds of waiting. Reads do not acquire it. Mutations release ownership after failures. The array cache only coordinates instances sharing that cache in the same process; this backend does not introduce an automatic filesystem or cross-process lock. The package consumer verifies sequential reading, logging and forgetting from a fresh process.

## DynamoDB storage

DynamoDbFailedJobProvider accepts an application-owned IAmazonDynamoDB client, application name and table name:

```csharp
services.AddLaravelFailedJobs(provider => new DynamoDbFailedJobProvider(
    provider.GetRequiredService<IAmazonDynamoDB>(), "my-application", "failed-jobs"));
```

Register the SDK client using the application's AWS configuration. Provision a table with string partition key application and string sort key uuid, and enable DynamoDB TTL on the numeric expires_at attribute. The provider does not create tables or dispose the client. Records include the original payload/exception, Unix-second failed_at, and a seven-day UTC expiration.

The official [AWS SDK for .NET package](https://www.nuget.org/packages/AWSSDK.DynamoDBv2/4.0.110.3) is centrally pinned and locked. Its Core dependency and Apache license metadata are checked by package verification; upstream notices are packaged in LICENSE.aws-sdk.md. The PHP reference runtime separately pins aws/aws-sdk-php 3.416.2 to execute the original AWS MockHandler tests.

LogAsync, IdsAsync, AllAsync, FindAsync and ForgetAsync accept cancellation tokens. The synchronous IFailedJobProvider methods bridge to those APIs and restore the caller's synchronization context. SDK exceptions propagate without aggregate wrapping. Application code can use the async methods directly to avoid blocking on SDK I/O.

Queries are scoped to the application partition, request reverse sort-key order and then sort the returned records by descending failure time. Equal timestamps keep service order. Matching Laravel's current implementation, All reads one query response and does not follow LastEvaluatedKey; returned CLR lists have contiguous indexes. Ids filters that response with Laravel's loose queue comparison. Find and Forget address the application/uuid key; successful deletion returns true even when a record is absent.

DynamoDB storage is neither countable nor prunable. Count and Prune throw NotSupportedException, and Flush explains that deletion uses expires_at TTL. Expired entries can remain visible until DynamoDB deletes them. Verification uses the real .NET SDK request/response pipeline with a local HTTP handler and test credentials; no live AWS service is contacted.

## Disabling persistence and checking capabilities

Register NullFailedJobProvider to explicitly disable failure storage:

```csharp
services.AddLaravelFailedJobs(_ => new NullFailedJobProvider());
```

Logging returns null without parsing payloads. IDs and records are empty, Find returns null, Count returns zero, Flush does nothing and Forget always returns true, including for unknown IDs. Queue failure events, exception reporting and retry behavior continue normally.

ICountableFailedJobProvider and IPrunableFailedJobProvider expose native administration capabilities. Database and file providers implement both; the null provider supports counting and is not prunable. DynamoDB advertises neither capability. The common IFailedJobProvider keeps its existing Count/Prune members for compatibility; invoking Prune on the null provider throws NotSupportedException. Generic administration can check the capability first:

```csharp
if (provider is IPrunableFailedJobProvider prunable)
    prunable.Prune(before);
```

## Reference coverage

The pinned fixture executes all 26 original database-provider tests: 15 numeric-provider methods and all 11 UUID-provider methods. All but the Stringable-ID read-boundary case use real native SQLite. Assertions run unchanged. Exact native exception string equality is validated before normalizing exception representations for CLR replay. The original JMac Stringable-ID case now runs with narrow read/resolver adapters that verify every configured argument and exact call count. Production conditional and ordering behavior still runs; the original strict assertion verifies that the Stringable becomes a string and the integer stays an integer. CLR replay uses real SQLite commands with a read-boundary adapter for the Stringable value and checks runtime types as well as order. No methods remain in either database-provider class.

Additional CLR tests cover reopening file-backed storage, pruning across multiple chunks, quoted table names and end-to-end synchronous failure recording. The database providers currently support SQLite; other database drivers remain further work.

The file-failed-jobs fixture executes all 15 original FileFailedJobProviderTest methods against real files with deterministic UUID/time factories. Original object equality checks run before exception-text normalization. Additional native observations cover retention limits, strict ID/filter behavior, loose numeric queue matching, inclusive pruning, future flush boundaries, deep payloads, malformed documents and real cache-lock release after an injected write failure. CLR tests also cover reopening, nullable IDs, extension fields, concurrent mutation through a shared cache and DI failure recording.

The failed-provider-capabilities fixture observes the production null provider and reflects native count/prune interfaces for all five implemented backend kinds. There is no separate original null-provider test class. CLR tests additionally verify unsupported pruning and unchanged queue failure events/propagation; the package consumer checks null storage and its capabilities.

The dynamodb-failed-jobs fixture executes all five original DynamoDbFailedJobProviderTest methods with the actual pinned PHP AWS SDK and MockHandler. UUID/time factories and the original test namespace's time function are deterministic; assertions run unchanged before exception normalization. CLR replay checks actual .NET SDK HTTP request bodies and response mapping, plus stable sorting, first-page behavior, cancellation, unwrapped SDK errors, context restoration and DI failure recording. Package verification exercises the public provider with a local SDK client adapter.
