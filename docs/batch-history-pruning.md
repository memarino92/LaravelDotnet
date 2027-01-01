# Batch-history pruning

`AddLaravelBatches()` registers the scoped `LaravelDotnet.Bus.BatchHistoryPruner`. Configure an `IBatchRepository`, then invoke it from an application or CLI host:

```csharp
services.GetRequiredService<BatchHistoryPruner>().Prune(
    new BatchPruningOptions { Hours = 24, UnfinishedHours = 72, CancelledHours = 48 },
    Console.Out, cancellationToken);
```

`Hours` defaults to 24. `UnfinishedHours` and `CancelledHours` are optional; null omits their phases, while zero explicitly runs them with the current instant as cutoff. Operations run in finished, unfinished, cancelled order, with a fresh clock reading for each supported phase. Each count describes the history remaining at that phase.

SQLite finished pruning uses `finished_at < cutoff`. Unfinished pruning requires a null finish timestamp and `created_at < cutoff`. Cancelled pruning requires a cancellation timestamp and uses `created_at < cutoff`, rather than the cancellation time. Cancelling a batch also stamps its finish time, so finished pruning can already remove cancelled history. Rows exactly on the cutoff remain until a later cutoff passes them. Pruning applies to repository metadata.

The existing `IPrunableBatchRepository` contract supplies all three operations and remains unchanged. `IPrunableBatchHistory` is an additive finished-only capability for other repository implementations. SQLite implements both. The pruner uses full capability first, then finished-only support. Unsupported phases report zero; normal execution returns zero even when the repository supports no pruning. Existing explicit full-interface implementations continue to work.

An optional `TimeProvider` supplies cutoff instants. An optional `TextWriter` receives deleted counts; omitted output is suppressed. Cancellation is checked before starting and between phases. Provider exceptions propagate immediately, preserving output from any already-completed phase. No timer or cleanup schedule is installed, and the API does not install an Artisan executable.

The `batch-pruning` fixture runs both original `PruneBatchesCommandTest` methods unchanged, including their received-call assertions for zero-hour options. Seven supplemental native command cases verify default/combined windows, finished-only and unsupported repositories, changing clocks and exceptions. CLR replay checks cutoff instants, order, counts and output; SQLite integration verifies real deletion, overlap and strict boundaries. Additional tests cover cancellation and existing explicit-interface implementations. The isolated package consumer prunes completed stored history after real batch retry/delivery.
