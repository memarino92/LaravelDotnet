# Missing models during queued command restoration

`CallQueuedHandler` treats `ModelNotFoundException` from `IQueueCommandSnapshot.Restore()` as a restoration failure. A truthy `deleteWhenMissingModels` payload flag deletes the job without invoking its handler. Otherwise the handler calls `QueueJob.Fail` with the original exception. A fake job records failure without deletion; a live queue supplies its normal failure callbacks and events.

```csharp
using LaravelDotnet.Queue;

[DeleteWhenMissingModels]
public sealed class NotifyAccount : Queueable, IShouldQueue
{
    public void Handle() { /* ... */ }
}
```

`SyncQueue` writes the flag from `[DeleteWhenMissingModels]` or a public `DeleteWhenMissingModels` member. Attributes inherit through base classes. An attribute takes precedence over a same-class default member, while a child's nonnull public member can override an inherited attribute. The existing `[DefaultValue]` convention lets the attribute reader distinguish changed CLR members from declared defaults.

The restoration catch covers only snapshot restoration. A `ModelNotFoundException` thrown by `Handle`, a middleware stage or a handler dependency follows the normal failure path, even when deletion is enabled. Other restoration exceptions propagate unchanged.

A deleted restoration failure returns normally, so synchronous processing emits its processed event rather than a failed event. If failure callbacks restore a missing command again, their restoration error propagates through the driver's existing failure lifecycle.

## Serializer and remaining contracts

Applications can provide `IQueueCommandSerializer` and `IQueueCommandSnapshot` implementations for restoration from external stores. The built-in serializer captures managed object graphs; database model identifier serialization and rehydration remain further queue contracts. This change does not automatically reload Eloquent models.

Batch success/failure recording for missing models and unique-lock cleanup through Laravel's hidden dispatch context remain to be ported. The two original batch-related `CallQueuedHandlerTest` methods are still outstanding.

## Reference coverage

The `queue-missing-models` fixture executes all three original missing-model delete/fail methods, verifying every original mock expectation and Laravel's real event fake. Native policy matrices check truthiness and inherited attribute/property precedence. CLR tests check that unrelated restoration errors and handler-thrown missing models propagate, and that live synchronous deletion emits processing success without failure.

Generate or verify with `./tools/fixtures.ps1 -Suite queue-missing-models -Php <pinned-php> [-Check]`.
