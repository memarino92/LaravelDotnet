# Queue worker iterations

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

The pinned fixture runs 35 original QueueWorkerTest methods with original setup, native Worker, event/exception fakes, Foundation exception handler and assertions. Exception objects are normalized only after native comparisons succeed. Six remaining methods are explicitly inventoried for custom callbacks and platform signals. CLR tests additionally cover database draining, job/runtime bounds, scope reset callbacks, looping vetoes, restart priority, cancellation, retry/failure, async callbacks, named handlers and deadlines. The package consumer runs object/named jobs and a bounded daemon.

Hosted-service integration, custom pop/kill callbacks and timeout/signal interruption remain further port work. Timeout metadata is recorded but is not yet enforced. Memory controls and exit statuses do not forcibly terminate the .NET process.
