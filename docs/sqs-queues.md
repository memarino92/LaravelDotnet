# SQS queues

Generated payloads retain `delay`: null for immediate submissions, or the resolved seconds for delayed submissions, including delayed bulk commands. Workers use it as retry backoff when `backoff` is absent or null. Explicit backoff values, including zero, take precedence. Raw submissions retain the supplied body.

The SQS driver uses an application-owned AWS SDK client and the existing bus, durable codec and worker. Its fixtures execute all 62 unchanged methods from the pinned `QueueSqsQueueTest` and all ten methods from `QueueSqsJobTest`. [AWS credential caching](aws-credential-cache.md) covers the 15 original connector cases. Broader subsystem parity remains further port work.

Register an application-owned AWS SDK `IAmazonSQS` client and a durable command schema:

```csharp
services.AddLaravelSqsQueue(
    provider => provider.GetRequiredService<IAmazonSQS>(),
    _ => new RegisteredQueueCommandCodec().RegisterJson<ImportOrders>("imports.v1"),
    defaultQueue: "imports",
    prefix: "https://sqs.us-east-1.amazonaws.com/123456789012");
```

Registration uses the shared queue manager, bus and worker. The client retains its application's lifetime; the transport does not dispose it. Credentials, endpoints, retry settings and HTTP configuration belong to that client. Raw/string handlers need no object codec. Producers and consumers must register the same stable aliases. The shared codec and optional encrypter provide the existing explicit-schema and encrypted-command behavior.

`GetQueue` applies registry forwards, then prefixes and suffixes queue names. A full queue URL is preserved. A suffix appears before `.fifo` and is applied once. Connection-specific forwards use the transport's logical `ConnectionName`.

`PushCommand`, `LaterCommand`, `BulkCommands` and their async counterparts submit durable commands. String-handler `Push`, `Later` and `Bulk` overloads accept application data. `PushRaw` sends a supplied body and optional SQS fields. `Pop` returns an `SqsJob`; `Clear` reads the approximate size and purges the selected queue. Async SDK operations accept cancellation tokens. Synchronous entry points restore the caller's synchronization context after using the async SDK.

Approximate `Size` sums visible, delayed and in-flight counts. `PendingSize`, `DelayedSize` and `ReservedSize` query individual attributes and default missing values to zero. As in native SQS, cross-queue totals return zero, inspection lists are empty, and oldest-pending time is unavailable.

Batch sends stop at the first failed request. Successful entries raise their queued events before an HTTP-successful response with rejected entries throws `SqsBatchException`. Its `ErrorCode`, `ServiceMessage` and `Result` retain the service failure metadata and full response, including successful entries. Exceptions raised by the SDK propagate unchanged. Native replays cover chunk limits, FIFO ordering, delay properties/attributes, rejection metadata and stopping after request failure.

After-commit batches prepare durable payloads during dispatch and send them when the configured `IQueueTransactions` callback runs. The default registration uses ambient .NET transactions and exposes callback completion through `QueueTransactions.Completion`. Rollback callbacks release acquired unique/debounce owners; an empty unique owner still registers a callback that does nothing. Capturing an empty owner prevents a later owner assignment from turning that callback into a release. Tests verify dispatch-time snapshots, callback registration and replacement-owner protection on ambient rollback.

FIFO queueable options omit per-message delay, default the message group to the logical queue name, and support explicit groups and deduplicator callbacks. Empty or ASCII-whitespace-only group strings fall back to the FIFO queue name. Standard queues support message groups for fair queueing. Callback arguments are the original payload and logical forwarded queue, before overflow storage. Callback/group results otherwise follow native falsey filtering. Named callbacks use the current producer scope and the existing queue deduplicator registry. The general registered JSON codec preserves their stable names and copied JSON state, including after restoring with a fresh codec. Unnamed delegates require an application-owned custom schema. Older command bodies without callback metadata remain readable.

`SqsOverflowOptions` selects cache offloading: `Enabled`, `Always`, `Store`, `DeleteAfterProcessing` and `FlushOnClear`. Payloads at least 1 MiB are offloaded when enabled; `Always` offloads smaller bodies as well. Pointer bodies use `laravel:sqs-payloads:` keys. Received jobs load the body lazily from that store and cache it for the attempt. Array cache storage is local to an application instance; use an appropriately shared cache implementation for separate producer/consumer processes. Purge flushing clears the configured store, matching the native option.

Received jobs expose the SQS message ID, full queue URL and approximate receive count. Release changes visibility; deletion acknowledges the receipt and can remove an overflow body. Worker execution restores durable commands into the consuming scope. Queueing/queued events preserve requested queue names and provider-assigned IDs; `JobQueued.Id` accommodates SQLite integer IDs and SQS string IDs.

Overflow pointers activate only for nonempty string values other than `"0"`. Empty, zero, null and non-string pointers retain their original bodies and do not resolve cache services, including on deletion. Only resolved offloaded bodies are cached; ordinary bodies are read from the received message. Cached overflow data survives changes to the backing cache during the same attempt. Cleanup removes only the pointed-to key after successful SQS acknowledgment; disabled cleanup and bodies without an active pointer leave the cache untouched.

The replay uses an actual AWS .NET SDK client with an isolated HTTP handler. Requests are signed, marshalled and validated by the SDK without network access. The current .NET receive API uses `MessageSystemAttributeNames`; the replay validates that field before normalizing its name to the older native SDK's `AttributeNames` observation. Mock receive responses include valid body checksums so SDK validation remains enabled. One original batch case supplies a success ID absent from its request: the .NET SDK rejects that malformed result before the driver, so that case preserves the original result at an isolated SDK-client boundary. Other request cases retain HTTP-pipeline validation.

Configured native service-boundary adapters verify arguments and exact call counts, with real repositories/array stores exercising flush behavior. Numeric PHP handler labels map to string handler names in the CLR replay; the deliberately injected native RuntimeException maps to the identical injected CLR exception. Serialized PHP closures map to named CLR delegates with explicit JSON state; native original-payload dedupe assertions run before normalization. CLR tests also cover legacy codec bodies, raw-callback rejection, custom schemas, scoped durable delivery, named FIFO callbacks, overflow restoration and rollback owner fencing. The package consumer verifies public SQS bus/worker integration and dependency license metadata through the built NuGet package.

The `sqs-jobs` fixture runs all ten original job tests unchanged against the production native job and AWS SDK mock handler. Native handler identity assertions run before marker normalization. Additional native observations cover inactive pointer shapes and non-cached ordinary bodies. CLR replay retains identity checks and uses the AWS .NET SDK HTTP pipeline for receipt operations; cache mutation proves one-time offload loading. Package verification releases one receipt, receives a second attempt and acknowledges its new receipt through the worker.
