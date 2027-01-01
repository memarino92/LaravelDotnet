# Queue clearing

`AddLaravelQueues` registers a scoped `QueueClearer`. Applications can expose it through their own CLI or administration surface.

```csharp
var clearer = scope.ServiceProvider.GetRequiredService<QueueClearer>();
var exitCode = clearer.Clear(new QueueClearOptions
{
    Connection = "database",
    Queues = "high, emails",
    IsProduction = environment.IsProduction()
}, Console.Out, confirm: () => AskForConfirmation());
```

`Prohibited` returns one before resolving storage. In production, `Force` bypasses confirmation; otherwise the optional callback must return true. Missing or declined confirmation cancels with exit code one. Applications supply their actual environment and confirmation policy.

An omitted/false-like connection uses the manager's current default. An omitted queue option (including `"0"`) uses the connection's configured `queue`, falling back to `default`. Database and SQS registration preserve their custom default queue as connection metadata. Custom factories may pass `defaultQueue` to `AddConnection`.

Comma-separated queue names are trimmed using PHP's whitespace characters, false-like names are removed and duplicates use loose numeric equality. Order is preserved: `high,, low,high` clears high then low; `1,01,1e0` clears only `1`. Counts are summed and reported with singular/plural job and queue labels. An empty selection clears nothing and succeeds with a zero count.

Transports opt in through `IClearableQueue`. Database and SQS implement it using their existing clear operations; other transports return an unsupported-driver message and exit code one. SQS retains its purge/count/overflow cleanup behavior. Calls are sequential: exceptions propagate and earlier clears remain effective. Cancellation is checked before resolving storage and before each clear; it cannot undo a completed clear.

The pinned `queue-clearing` fixture runs all five original Laravel tests with unchanged method bodies/assertions, using import adapters for application bootstrap and command observation. Ten native policies cover numeric uniqueness, empty selections, defaults, unsupported/prohibited execution and partial failure. CLR tests also check production guards, real SQLite storage, configured defaults, scoped registration and cancellation.
