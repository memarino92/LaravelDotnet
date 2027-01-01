# Failed-job retries

`LaravelDotnet.Queue.Failed.FailedJobRetrier` implements Laravel's failed-job requeue workflow. Register `AddLaravelFailedJobs(...)` alongside the queue services and resolve the scoped retrier:

```csharp
var result = services.GetRequiredService<FailedJobRetrier>().Retry(
    new FailedJobRetryOptions { Ids = ["all"] }, Console.Out, cancellationToken);
```

`Ids` selects explicit provider IDs. A single `"all"` selects the provider's IDs. `Queue` selects IDs for that queue and takes precedence over explicit IDs and ranges, except for the single `"all"` case. `Ranges` adds inclusive ascending or descending numeric ranges such as `"1-5"`. Explicit/range IDs are deduplicated by string value and false-like values are omitted, matching Laravel. Provider-selected IDs retain their order and are not filtered again. Invalid range syntax is ignored; valid ranges require 64-bit integer bounds. PHP 8.4's character range rule is preserved: `"1-3"` supplies string IDs, while `"01-03"` supplies integer IDs.

The optional `TextWriter` receives progress, missing-job messages and per-key `DONE`/`FAIL` entries. Omitting it suppresses output. This is an API for CLI/application hosts; the package does not install an Artisan executable. `FailedJobRetryResult` reports retried jobs and missing selections.

For each selected job, the retrier publishes `JobRetryRequested`, resolves its connection, prepares the payload/options, pushes the raw message, then forgets the provider key. Missing IDs and empty groups report errors and continue. A failed push propagates its original exception, retains that failure record, and stops iteration before reading another lazy row. Application event/option/deadline errors also propagate. A successful push is acknowledged before cancellation takes effect, preventing that known-successful message from remaining marked as failed. Cancellation disposes active iterators without consuming the next group row.

## Collections and lazy providers

Existing `IFailedJobProvider` implementations remain compatible. A provider can additionally implement `IFailedJobRetryLookupProvider.FindForRetry(id)` and return either `FailedJobRetryLookup.Single(job)` or `FailedJobRetryLookup.Many(entries)`. `Many` accepts an `IEnumerable<KeyValuePair<object?, FailedJob>>`; its keys are passed unchanged to `Forget`, independently of each job's `Id`. Use a generator for lazy retrieval. An empty group remains distinct from a missing single job. A group is enumerated once and disposed on completion, cancellation or failure; overlapping groups can retry the same job more than once, as in Laravel.

## Payloads and schemas

The retrier resets a non-null `attempts` field to zero. It refreshes `retryUntil` from a restored job's `RetryUntil` method or the existing .NET property/field equivalents, or its `[RetryFor]` attribute. Jobs without a deadline definition keep the existing field unchanged. The outer JSON is reserialized; the encoded command body, UUID and unrelated metadata retain their values.

Command inspection uses explicit durable schemas, never CLR type names supplied by the failed payload. Database/SQS queues expose `IQueueRetryCommandRestorer` so their configured codecs, model-restoration scope and encryption services apply. Other transports can implement that interface or provide an `IQueueCommandCodec` to the retrier. A registered codec's `TryDecode` returns false for unknown aliases, allowing their opaque command bodies to be requeued without executing unknown types; malformed formats and authentication errors propagate. Custom codecs default `TryDecode` to their existing `Decode` behavior.

Encrypted commands are decrypted only for inspection; their stored ciphertext remains unchanged. A missing model during restoration keeps the existing deadline and skips queueable-option extraction. Missing-model exceptions thrown later by deadline/option callbacks propagate normally.

`IQueueableOptionsProvider` allows transports to derive raw-send options from the restored job. SQS implements it, preserving FIFO group/deduplication handling. Those callbacks receive the **original failed payload**, while the raw send receives refreshed attempts/deadline metadata. Register the relevant command schemas to restore job-specific options; an unknown alias provides no reconstructed job properties. The default FIFO queue options still apply.

All 32 original `QueueRetryCommandTest` methods run in the pinned native harness, with strict service-boundary expectations and original assertions. CLR replay compares calls and semantic console output; separate checks verify native range-selection vectors, real SQLite/worker delivery, constructor-owned encryption, SQS SDK requests, cancellation and error boundaries. Timing/padding and inert serialized PHP command fields are normalized after native assertions. The recorder never enumerates lazy inputs or runs deserialization hooks while inspecting their serialized state.

Use [failed batch retries](failed-batch-retries.md) to retry the failed UUIDs recorded in batch metadata, with optional command isolation and the native batch command's exit conventions.
