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

ParseQueue(argument) returns a `(Connection, Queue)` tuple. A bare queue name uses the manager's default driver; an empty or string `"0"` queue becomes `default`. Only the first colon separates connection and queue. A leading colon preserves an empty connection, additional colons remain in the queue, and whitespace is preserved.

The reference fixture runs all 17 original QueuePauseResumeTest methods with their assertions. Its original cache-factory double boundary is replaced by a concrete Factory that returns the same real native Repository, including the custom ArrayStore used by the cross-slot regression. All original method bodies and cache behavior execute unchanged. Six additional parsing observations come from the native trait. CLR tests also cover shared scopes, global resume isolation, duplicate inputs, TTL boundaries and default-store changes. Worker integration is described in [worker iterations](queue-worker.md).

`AddLaravelQueues` also registers scoped `QueueProcessingControls` for application/CLI pause and resume operations:

```csharp
var controls = scope.ServiceProvider.GetRequiredService<QueueProcessingControls>();
int paused = controls.Pause("database:emails", output: Console.Out);
int resumed = controls.Resume(all: true, output: Console.Out);
```

`Pause` returns one without changing signals when the scope's `Worker.Pausable` is false. `Resume` remains available when pausing is disabled. The native PHP command uses a static worker setting; .NET uses the existing worker instance setting. `all: true` takes precedence over the supplied name, but the pause-disabled guard takes precedence over `all`. Without `all`, null, empty and bare `"0"` names report an error and return one. Qualified `database:0` parses to the default queue. Success returns zero and writes the native command's informational message.

Controls reuse manager cache operations and events, with no transport connection resolution. Global resume preserves individual pauses. Cache and listener exceptions propagate; a listener failure may leave its already-applied signal change in place and prevents the success message. Cancellation is checked before changing state. Applications exposing Laravel's `queue:continue` alias should route it to `Resume`; this library supplies the service rather than an Artisan executable.

The `queue-processing-controls` fixture records 30 production command observations using the real native manager, parser, cache and events. The pinned tree has no dedicated pause/resume command tests; the original manager tests remain separately covered. CLR replay checks messages, status, final signals and event-time signals. Integration tests cover daemon delivery, shared scopes, global/individual isolation and cancellation. Package verification checks selected-queue controls and global resume isolation.
