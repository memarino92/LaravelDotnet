# Queue worker iterations

Jobs can declare `[RetryFor(minutes: 10)]` to set an absolute retry deadline when their payload is created. That deadline takes precedence over attempt limits and is not extended by later reservations. See [queue retry windows](queue-retry-windows.md).

AddLaravelQueues and AddLaravelDatabaseQueue register a scoped Worker. Run one polling iteration with:

```csharp
var worker = scope.ServiceProvider.GetRequiredService<Worker>();
await worker.RunNextJobAsync("database", "high,default",
    new WorkerOptions { MaxTries = 3, Backoff = "2,10,30", Sleep = 1 },
    cancellationToken);
```

Connections must implement IQueueConsumer; DatabaseQueue does. Comma-separated queues are tried in order without trimming. An iteration returns the claimed QueueJob, or null after sleeping when no job is available. WorkerOptions defaults are one allowed attempt, zero backoff and three seconds of empty-queue sleep. SleepAsync is virtual and uses TimeProvider-backed Task.Delay. Cancellation stops polling/sleep; a claimed job finishes its current execution. The worker does not create a background process. Create and dispose application scopes according to your job lifetime requirements.

Before polling, the worker emits JobPopping. It skips paused queues and emits WorkerQueuePaused/WorkerQueueResumed only on observed transitions. DI workers use the shared cache repository. Workers constructed manually enable cache/pausing with SetCache. Pausable can disable pause polling on that worker instance. JobPopped follows a successful claim. Pop errors are reported and cause a one-second error sleep followed by the configured empty sleep, matching native single-iteration behavior.

ProcessAsync executes a supplied QueueJob and propagates execution errors; RunNextJobAsync reports them and returns the job. QueueJob.FireAsync defines execution for custom transports. DatabaseJob restores registered durable commands and runs CallQueuedHandler, including middleware, chains and existing completion behavior supported by the command's schema. Command Failed callbacks run on permanent failure before JobFailed. Async failure callbacks are awaited through the synchronous job failure contract without capturing a caller synchronization context.

JobProcessing precedes attempt/deadline checks. JobProcessed follows successful execution, including already-deleted jobs. A voluntary release also emits JobReleased. Errors emit JobExceptionOccurred and release an eligible job with JobReleasedAfterException. JobAttempted always includes the error, nullable duration and memory metric; Successful() also checks HasFailed. Duration is rounded milliseconds. MemoryUsage uses process peak working-set MiB as the CLR adaptation of native peak-memory reporting.

The job's MaxTries overrides WorkerOptions.MaxTries; zero means unlimited attempts. A nonzero RetryUntil deadline takes precedence over count limits. A job may start exactly at its deadline, but an error at that instant fails it. Already-exceeded limits produce MaxAttemptsExceededException with its Job. DateTime/DateTimeOffset RetryUntil properties or parameterless methods are normalized into Unix-second payload deadlines during database submission.

Backoff uses the job value before worker options. Comma-separated strings and CLR sequences choose the attempt's entry and reuse the last entry for later attempts, including the native zero-attempt edge. MaxExceptions counters use `job-exceptions:{uuid}` with a one-day lifetime. Jobs opting into countCrashesAsExceptions leave `job-processing:{uuid}` markers during execution; an unfinished previous attempt counts toward the exception budget. Completed, released and thrown attempts clear their processing marker. These policies use the configured cache and inherit its process-local limitations.

IQueueExceptionReporter receives failures. A reporter or scoped service implementing IQueueExceptionRetryPolicy can stop retries for selected errors. ReportJobExceptions controls execution-error reporting on that worker instance; pop errors are always reported. This instance setting replaces the PHP process-global switch.

## Named handlers

Register aliases before consuming named payloads:

```csharp
services.AddScoped<MailHandler>();
// In the application scope:
scope.ServiceProvider.GetRequiredService<QueueHandlerRegistry>()
    .Register<MailHandler>("mail");
queue.Push("mail@Send", data);
```

The registry maps aliases to application types; payload text never loads arbitrary CLR types. Types resolve through DI or ActivatorUtilities, so register disposable/scoped handlers with DI for their ownership policy. A bare alias invokes Fire; alias@Method invokes that public method with `(QueueJob job, object? data)`. Handlers control their own deletion/release, matching named handler behavior. An optional public Failed method receives `(object? data, Exception? error, string? uuid, QueueJob job)`. Task/ValueTask results are awaited. Encoded-command aliases are reserved.

## Daemon lifecycle

DaemonAsync runs repeated iterations and returns an exit status without exiting the host process:

```csharp
int status = await worker.DaemonAsync("database", "high,default",
    new WorkerOptions { StopWhenEmpty = true, Sleep = 1, Memory = 256 },
    cancellationToken);
```

WorkerStarting, WorkerIdle and WorkerStopping describe lifecycle transitions. Looping listeners can veto a polling iteration by returning false. An optional constructor maintenance callback also gates polling unless Force is true; local Paused still applies. The optional resetScope callback runs before each polling attempt. It does not create or replace a DI scope automatically. A worker is intended for sequential use within the application's chosen scope/lifetime policy.

StopWhenEmpty exits after an empty poll. StopWhenEmptyFor measures idle seconds since the last processed job or daemon start. MaxJobs counts claimed jobs; MaxTime limits elapsed seconds. Rest sleeps after a processed job. Memory accepts numeric MiB or a percentage such as `"50%"`; nonpositive values disable the limit. CLR memory limits use current managed-memory estimates and GC-reported available memory, adapting PHP's engine-memory/ini limit model. Memory limits are checked between jobs, not as an allocation ceiling. They return status 12 by default; MemoryExceededExitCode is configurable.

Cancellation or ShouldQuit stops gracefully with Interrupted and status zero. A claimed job completes its execution before the next stop check. Idle sleep is cancellable. Paused/maintenance iterations sleep at least one second even when configured Sleep is zero. The async loop yields between continuing iterations. Each invocation resets its counters/timestamps. JobsProcessed, LastJobProcessedAt and LastStopReason expose its final state; WorkerStopping also carries options identity, current managed memory, connection and queue.

The restart signal key is `illuminate:queue:restart`. With Restartable enabled, changing its cached value after daemon start requests a clean exit. Stop priorities match Laravel: lost connection, interruption, memory, restart, empty queue, idle duration, runtime, then job count. Array-cache restart/pause signals remain process-local. StopOnLostConnection controls early clean exit after a detected disconnect. LaravelDotnet.Database.LostConnectionDetector uses all 81 pinned native message patterns and an optional DetectUsing callback for additional cases. The list is generated from native fixture data by tools/generate-queue-lost-connections.py and checked by the local merge gate.

## Custom worker callbacks

SetName identifies a worker for custom selection. PopUsing(name, callback) registers an async WorkerPopCallback receiving `(QueuePop pop, string queues)`; pass null to remove it. The callback can return a selected job or null. QueuePop accepts a queue and optional polling index; drivers implementing IIndexedQueueConsumer receive that index. The ordinary priority path also forwards each original queue-list index. A custom callback replaces ordinary selection, including automatic pause filtering, so it owns its selection policy. JobPopping/JobPopped and pop-error reporting still apply.

Pop and kill callbacks use AsyncLocal registration, adapting PHP process globals to .NET asynchronous execution contexts. Dictionary updates copy state so child-context changes do not mutate a parent's hooks. Configure hooks in the context that runs the worker and clear them when finished. Callbacks should not outlive captured application scopes.

Kill(status, options, reason, connection, queues) emits WorkerStopping, invokes a registered KillUsing callback, then terminates the current .NET process with the requested status. A returning callback continues to termination; a throwing callback intercepts it, as in Laravel's native test. This is the explicit hard-termination API for a dedicated worker process. The protected TerminateProcess boundary can be overridden for another host policy and must not return. Stop and normal daemon limits continue to return statuses without terminating the process.

The pinned fixture now runs 41 original QueueWorkerTest methods with original setup, native Worker, event/exception fakes, Foundation exception handler and assertions/exception expectations. Exception objects are normalized only after native comparisons succeed. No original methods remain in that class. On Windows, the two timeout tests model signal registration/alarm arming and directly invoke Laravel's production callback; this does not validate OS signal delivery. A narrow expectation adapter calls the production queued-handler getter and verifies its expected call count for the two native notification tests. CLR tests additionally cover bounded execution, retries, callbacks, hook isolation/errors, indexed polling, database selection, named handlers, pauses and deadlines. The package consumer verifies callback dispatch and launches an isolated child process to assert hard termination status and stopping-event order.

## Active job interruption

Commands implementing IInterruptible receive Interrupted(int signal) through worker.NotifyJobOfSignal(signal). CurrentJob exposes the active transport job; GetRunningCommand() exposes its command only while the queued-handler pipeline executes. Completed commands cannot receive later notifications. JobInterrupted follows a successful callback and carries the connection, job and signal. Callback failures propagate from explicit notifications.

Interrupt(signal, options, connection, queues) requests graceful shutdown, emits WorkerInterrupted, then notifies the command. DaemonAsync cancellation invokes this path with signal 15; notification errors go to the worker exception reporter. Callbacks may run on the cancelling thread and should complete promptly. Notification can release an asynchronous command; its handler completion waits until notification and JobInterrupted finish before emitting JobProcessed. Cancellation still waits for an uncooperative claimed job to finish. Direct RunNextJobAsync cancellation only controls polling and sleep.

## Timeouts

DaemonAsync arms a watchdog for each claimed job or idle iteration, including post-job Rest. A job's Timeout overrides WorkerOptions.Timeout (default 60 seconds); zero or negative disables the alarm. RunNextJobAsync does not arm an alarm, matching native single-iteration behavior. The watchdog uses the worker TimeProvider and runs independently so synchronous blocking commands can time out. Each iteration cancels and joins its watchdog before continuing or returning.

HandleJobTimeout runs the timeout policy explicitly: notify signal 14, report notification failures, apply attempt/deadline and exception budgets, honor ShouldFailOnTimeout, then emit JobTimedOut. The default KillOnTimeout terminates the entire worker process using TimedOutExitCode (default 1), after WorkerStopping. Run daemon workers in dedicated processes when enabling this policy. Timeout callbacks execute on the watchdog thread; command interruption callbacks and listeners must support this concurrency. Queued-handler completion waits for timeout policy dispatch before finishing cleanup.

KillOnTimeout=false throws TimeoutExceededException instead of terminating. .NET cannot forcibly unwind arbitrary user code: the daemon retains its scope and waits for its current execution before observing that exception. An uncooperative job can therefore prevent this mode from returning. The package consumer validates automatic hard termination of a synchronously blocked command in a bounded child process, including notification/event order. Hosted-service integration remains further work.

Dedicated Unix processes can explicitly own `worker.ListenForSignals(connection, queues, options)` for graceful quit/terminate/interrupt and pause/resume handlers. Interruption wakes idle polling without synthesizing an extra termination event. The returned subscription must be disposed before releasing the worker scope; ordinary daemon calls do not install process-wide handlers automatically. Only one daemon can run on a worker instance at a time. See [worker process signals](worker-signals.md) for lifetime, platform limits and real Linux package-consumer verification.
