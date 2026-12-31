# Queueable job options

Derive commands from `Queueable` to store dispatch options independently of the `IShouldQueue` marker. The command bus uses queue, connection and delay options when selecting a driver.

```csharp
public sealed class ImportAccounts : Queueable, IShouldQueue { }

var command = new ImportAccounts();
command.AllOnConnection("redis")
    .AllOnQueue("imports")
    .OnGroup("account-imports")
    .WithDelay(30)
    .AfterCommitDispatch();
```

`AllOnConnection` sets both `Connection` and `ChainConnection`; `AllOnQueue` sets both `Queue` and `ChainQueue`. Later `OnConnection`/`OnQueue` calls change only the current job, leaving chain defaults intact. Passing null clears the corresponding values. These methods accept the [same enum names](queue-routing.md) as other routing APIs.

`WithDelay` retains the supplied value, including dates, intervals, arrays or null. `WithoutDelay` replaces it with zero. `AfterCommitDispatch` and `BeforeCommitDispatch` set the nullable `AfterCommit` flag used by the synchronous driver's transaction handling. The `Dispatch` suffix avoids a C# method/property name collision.

## Grouping, deduplication and middleware

`OnGroup` stores a queue message group. `WithDeduplicator` stores a CLR delegate or clears it with null:

```csharp
command.WithDeduplicator((Func<string, string>)(payload => "imports:" + payload));
command.Through(new object?[] { firstMiddleware, secondMiddleware });
```

`Through` replaces the middleware list. A single object becomes a one-element list, an array is copied in order, and null produces an empty list. The list snapshot retains the identity of its middleware objects. Delegates and middleware are included in managed command capture; each restore receives an independent captured graph.

`MessageGroup`, `Deduplicator`, `Middleware`, `DebounceOwner`, `UniqueLockOwner`, `ChainConnection` and `ChainQueue` expose the stored options. Message grouping and deduplication are metadata for supporting queue drivers. The [queued handler](queued-job-middleware.md) executes job middleware. [Pending batches and chains](pending-batches.md) integrate chain execution; debounce acquisition remains further work.

## Reference coverage

The `queueable-options` fixture runs all four original `QueueableTest` methods across all 16 provider rows. Additional native sequences cover groups, delay/reset, commit flags, middleware wrapping/replacement, deduplicator invocation/reset and independent chain defaults. CLR tests verify list snapshot ownership and managed capture/restore of options, middleware and captured delegate state.

Regenerate or verify with `./tools/fixtures.ps1 -Suite queueable-options -Php <pinned-php> [-Check]`.
