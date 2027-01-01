# Queue pause and resume controls

QueueManager stores pause signals in the application's default cache repository. AddLaravelQueues and AddLaravelDatabaseQueue register the required CacheStoreRegistry. A manager constructed manually needs that registry in its service provider. Connection resolution is unnecessary for these controls:

```csharp
manager.Pause("database", "emails");
manager.PauseFor("database", "notifications", TimeSpan.FromMinutes(5));
bool paused = manager.IsPaused("database", "emails");
manager.Resume("database", "emails");
```

Pause sets an indefinite individual signal; PauseFor sets its lifetime. Numeric seconds truncate to whole seconds; zero/negative lifetimes remove the signal. TimeSpan intervals and DateTimeOffset/DateTime deadlines round positive remaining time up to whole seconds, following the native cache repository. Null TTL is indefinite. DateTime uses CLR timezone semantics. QueuePaused events retain the original TTL argument.

PauseAll sets the global signal. ResumeAll clears that signal and preserves individual pauses. Resume clears only the named individual signal. IsPaused is true when either signal is truthy. GetPausedQueues(connection, queues) filters the supplied list, preserving order and duplicates. It reads the global signal separately and batches only the individual keys, following Laravel's cross-slot regression test. Names accept the same string/scalar/annotated enum forms as other queue APIs.

Keys match Laravel: `illuminate:queues:paused` globally and `illuminate:queue:paused:{connection}:{queue}` individually. Each operation selects the current CacheStoreRegistry default store. Managers in different scopes share signals when that store is shared. The currently supported array store is process-local; it does not provide cross-process coordination.

An EventDispatcher receives QueuePaused, QueueResumed, QueuesPaused and QueuesResumed after each corresponding cache operation. Individual events expose Connection and Queue, plus Ttl for QueuePaused. Events also occur when resuming an already unpaused queue or when a nonpositive pause lifetime removes its key. Pausing records worker control state; submission and direct DatabaseQueue.Pop continue to operate. [Worker iterations](queue-worker.md) poll these signals before claiming jobs.

ParseQueue(argument) returns a `(Connection, Queue)` tuple. A bare queue name uses the manager's default driver; an empty or string `"0"` queue becomes `default`. Only the first colon separates connection and queue. A leading colon preserves an empty connection, additional colons remain in the queue, and whitespace is preserved. This ports the console ParsesQueue behavior without adding console commands.

The reference fixture runs all 17 original QueuePauseResumeTest methods with their assertions. Its original cache-factory double boundary is replaced by a concrete Factory that returns the same real native Repository, including the custom ArrayStore used by the cross-slot regression. All original method bodies and cache behavior execute unchanged. Six additional parsing observations come from the native trait. CLR tests also cover shared scopes, global resume isolation, duplicate inputs, TTL boundaries and default-store changes. CLI commands and worker lifecycle behavior remain further work.
