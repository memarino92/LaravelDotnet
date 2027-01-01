# SQS queues

The SQS driver is under active porting. Its native fixture currently executes 35 unchanged methods from the pinned `QueueSqsQueueTest`; 27 methods remain inventoried. The branch has not completed the full local merge gate. The following APIs describe the current implementation, with further native replay required for the remaining submission, event, serialization and job lifecycle behavior.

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

FIFO queueable options omit per-message delay, default the message group to the logical queue name, and support explicit groups and deduplicator callbacks. Standard queues support message groups for fair queueing. Callback arguments are the original payload and logical forwarded queue, before overflow storage. Empty callback/group results follow native falsey filtering. Named callbacks use the current producer scope and the existing queue deduplicator registry.

`SqsOverflowOptions` selects cache offloading: `Enabled`, `Always`, `Store`, `DeleteAfterProcessing` and `FlushOnClear`. Payloads at least 1 MiB are offloaded when enabled; `Always` offloads smaller bodies as well. Pointer bodies use `laravel:sqs-payloads:` keys. Received jobs load the body lazily from that store and cache it for the attempt. Array cache storage is local to an application instance; use an appropriately shared cache implementation for separate producer/consumer processes. Purge flushing clears the configured store, matching the native option.

Received jobs expose the SQS message ID, full queue URL and approximate receive count. Release changes visibility; deletion acknowledges the receipt and can remove an overflow body. Worker execution restores durable commands into the consuming scope. Queueing/queued events preserve requested queue names and provider-assigned IDs; `JobQueued.Id` accommodates SQLite integer IDs and SQS string IDs.

The replay uses an actual AWS .NET SDK client with an isolated HTTP handler. Requests are signed, marshalled and validated by the SDK without network access. The current .NET receive API uses `MessageSystemAttributeNames`; the replay validates that field before normalizing its name to the older native SDK's `AttributeNames` observation. Mock receive responses include valid body checksums so SDK validation remains enabled. Configured native service-boundary adapters verify arguments and exact call counts, with real repositories/array stores exercising flush behavior. Numeric PHP handler labels map to string handler names in the CLR replay; the deliberately injected native RuntimeException maps to the identical injected CLR exception. Integration tests exercise scoped durable delivery and named FIFO callbacks with overflow restoration and cleanup. Broader SQS parity remains in progress.
