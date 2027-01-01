# Queue work command port status

`QueueWorkCommand` provides one-job and daemon execution, typed worker options, queue selection, timestamps and text/JSON status output. Applications own their console entry point; the shared [console input binder](console-input-binding.md) parses command tokens, while the general console kernel remains further work.

```csharp
using var scope = services.CreateScope();
var command = scope.ServiceProvider.GetRequiredService<QueueWorkCommand>();
return await command.ExecuteAsync(new QueueWorkCommandOptions
{
    Connection = "database",
    Queue = "high,default",
    StopWhenEmpty = true,
    Json = true
}, Console.Out, stoppingToken);
```

`AddLaravelQueues` registers the scoped command. `FromInput(CommandInputBinder.Bind(QueueWorkCommand.Signature, tokens))` binds selected-command tokens. `FromOptions` converts a host's parsed dictionary, accepting keys with or without the `--` prefix. It preserves deprecated delay precedence and daemon compatibility. Once mode returns status zero after one polling iteration; daemon mode returns the worker's stop status. A command invocation owns only its output subscriptions, while failure persistence uses the existing queue failure listener.

Dedicated Unix daemon hosts can explicitly set `ListenForSignals = true`; the command registers handlers using the exact options supplied to its daemon and disposes them before releasing its output listeners. Windows hosts use `stoppingToken`. See [process signals](worker-signals.md) and [worker timeouts](queue-worker.md) for process lifetime and timeout policy.

The `queue-work-command` reference fixture pins `WorkCommandTest.php`, production `WorkCommand`, `Worker`, `WorkerOptions` and the console command base. Ten observations execute the real command constructor, Symfony option binding, queue selection, worker option construction and one-job/daemon dispatch. A controlled worker boundary checks the configured name and cache identity and records the selected mode. It does not execute jobs or emulate command output. Two independent exports match deterministically.

The observations cover signature defaults, configured and explicit queues, false-like queue options, `--once`, deprecated `--daemon` and `--delay`, backoff lists, and all worker options. Native scalar strings remain visible in the fixture; the CLR command must convert them to its typed options without changing their meaning.

The separate [full native runner](../tools/reference-framework/README.md) executes all nineteen original integration methods unchanged under real Laravel, Testbench and PHPUnit. It passes 19 tests with 48 assertions, including the strict cache mocks and real SQLite persistence. The option fixture lists these methods as `integrationMethods` and records the runner separately; it does not emulate their output or execution.

CLR counterparts cover the nineteen methods using actual SQLite queues and failed-job persistence, with deterministic clock/memory boundaries. An explicit coverage inventory rejects newly added native methods until a counterpart exists. Text output distinguishes running, completed, released and failed jobs; manually failed jobs do not print completion. It includes elapsed runtime, configurable column width (default 80), and verbose ID/connection/queue/managed-memory details. Thirteen additional native formatter observations cover millisecond and cascaded short-unit output. JSON includes queue pause/resume, job state and stop reasons. Command-owned event subscriptions are disposed on completion and failure, preserving unrelated listeners and existing failed-job logging. Quiet output still executes jobs. Supply a `TimeZoneInfo` to the command constructor to select its output timezone; the default is UTC.

`Worker.FlushStickyConnections` defaults to false. Database queue connections are registered in a scoped `DatabaseConnectionRegistry`; enabling the flag clears their modification state before daemon polling. `SetDatabaseConnections` configures a manually constructed worker without changing its constructor. Query builder writes update connection state; reads and empty/ignored mutations preserve it, and an explicit reset clears it. Twenty additional native SQLite observations cover successful, ignored, empty and failed mutations and resets. Connection ownership stays with the application. Read-replica routing remains further work.

The broader query-builder/worker run passes 292 tests; the command-specific suite passes 45. Fresh NuGet consumers run one-job and daemon commands in separate processes, verifying ordered restoration, worker naming, JSON fields, stop reasons, opt-in state reset and acknowledgement. The Linux queue/process partition passes 161 tests and fresh-package verification, including real command-owned Unix signal delivery. The full local completion gate is required before merge.
