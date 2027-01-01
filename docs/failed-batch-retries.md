# Failed batch retries

`LaravelDotnet.Queue.Failed.BatchFailedJobRetrier` retries the failed job IDs stored on selected batches. Register batch metadata, queues and failed-job services, then resolve the scoped retrier:

```csharp
var exitCode = services.GetRequiredService<BatchFailedJobRetrier>().Retry(
    new BatchFailedJobRetryOptions { Ids = [batchId], Isolated = true },
    Console.Out, cancellationToken);
```

The registration uses `IBatchLookup` from `AddLaravelBatches()` and delegates each failed ID to `FailedJobRetrier` with child output suppressed. A batch repository must be configured. Use failure-provider IDs that match the UUIDs stored in `Batch.FailedJobIds`, such as `DatabaseUuidFailedJobProvider`. A directly constructed retrier accepts an `IBatchLookup`, a `Func<string, CancellationToken, int>` child retry delegate and an optional mutex, allowing other CLI/application hosts to supply their own command boundary.

Batch IDs retain order, are deduplicated, and omit null, empty strings and `"0"`. An empty selection returns zero without lookup or progress output. Missing batches and batches without failed jobs produce messages, set the overall exit code to one and allow later batches to continue. For a valid batch, each stored failed ID is retried separately.

The pinned Laravel task renderer reports normal child returns as `DONE`, including nonzero exit codes. The overall exit code still reflects missing/empty batches. A missing failed-job record also retains the child retry command's zero exit convention, with its detailed output suppressed. `DONE` therefore describes normal child completion; inspect the queue/failure store when verifying delivery. A thrown child exception renders `FAIL`, propagates and stops further retries. Cancellation also stops before the next child and releases isolation.

Requeueing does not clear batch failure IDs. Successful worker delivery updates the batch through the existing `IBatchable` and `IInteractsWithQueue` contracts. The isolated package consumer and SQLite integration exercise that complete path.

## Isolation

`Isolated` enables nonblocking `IBatchRetryMutex` acquisition. The identity is the comma-joined, filtered batch IDs in their supplied order, matching Laravel. Contention prints the already-running message and returns `IsolationExitCode` (zero by default), without looking up batches or invoking child commands. An owned lease is disposed after normal completion, missing batches, cancellation or an exception.

The default `ArrayBatchRetryMutex` uses the current default `CacheStoreRegistry` repository's array store and one-hour leases. It publishes the native-style key through `MutexName(identity)`. It creates no timers or processes and provides **process-local** isolation. Register a custom `IBatchRetryMutex` to coordinate independent processes or machines. Custom registrations are preserved by `AddLaravelFailedJobs`.

The .NET lease retains its original store and owner token. A late disposal cannot remove a replacement lease after expiration; this owner fencing is a defensive extension to the native command mutex's force-release behavior. Each acquisition selects the current configured default store, while disposal releases the store that actually owns that lease.

All three original `RetryBatchCommandTest` methods run unchanged in the pinned native harness. Seven supplemental native cases cover successful children, nonzero returns, mixed/missing batches, lock contention/custom exit codes, child exceptions and empty selections. CLR replay compares output, exit codes and repository/mutex/child call order. Additional checks cover shared DI scope isolation, store switching, cancellation, expired owners and real failed-job/worker batch accounting. This is a host API; the package does not install an Artisan executable.
