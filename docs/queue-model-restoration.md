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

Unique-lock cleanup through Laravel's hidden dispatch context remains further work.

## Batch accounting when restoration fails

For a command type implementing `IBatchable`, deletion due to missing models records batch success before deleting the job. It uses `payload.data.batchId` and the job UUID without restoring the command again. A registered `IBatchRepository`, a nonempty string batch ID and a nonempty UUID are required; missing rows or missing metadata skip accounting. The literal string `"0"` is a valid payload batch ID here, following the native strict-string checks.

`FailedAsync(snapshot, error, job, data, uuid)` also handles missing-model restoration errors. It looks up `data.batchId`, records the supplied failure exception and then rethrows the restoration exception. `data` and `uuid` are optional: when omitted, the method uses the job payload and UUID. Failure accounting does not require a batchable command type because the original command cannot be restored. The original failure and restoration failure retain their own identities. Accounting errors propagate; success accounting failure prevents deletion.

`ModelNotFoundException` accepts an optional `message` while retaining its CLR model type and IDs. The default model-based message is unchanged.

## Reference coverage

The `queue-missing-models` fixture executes all three original missing-model delete/fail methods, verifying every original mock expectation and Laravel's real event fake. Native policy matrices check truthiness and inherited attribute/property precedence. CLR tests check that unrelated restoration errors and handler-thrown missing models propagate, and that live synchronous deletion emits processing success without failure.

Generate or verify with `./tools/fixtures.ps1 -Suite queue-missing-models -Php <pinned-php> [-Check]`.

The `queue-missing-model-batches` fixture executes both original batch-related handler tests with every mock expectation, including the success path's payload/UUID reads. Additional native matrices cover repository registration, command traits, strict batch IDs and UUID absence. CLR tests cover real sync queue payloads, missing rows, lazy repository resolution and original/restoration error identity. Together with the other handler suites, all eight original `CallQueuedHandlerTest` methods are now exercised.
