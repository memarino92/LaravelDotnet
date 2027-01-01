# Worker process signals

The native fixture captures twelve observations from the pinned production `Worker::listenForSignals` method. Its PCNTL boundaries capture registration and invoke actual Laravel callbacks; this fixture does not deliver OS signals. All original worker tests continue to run through the existing `queue-worker` fixture. Separate Linux package-consumer children verify real OS delivery.

For a dedicated Unix worker process, explicitly own the registration lifetime:

```csharp
var options = new WorkerOptions { Sleep = 3 };
using var signals = worker.ListenForSignals("database", "high,default", options);
return await worker.DaemonAsync("database", "high,default", options, stoppingToken);
```

`SIGQUIT`, `SIGTERM` and `SIGINT` request graceful interruption, emit `WorkerInterrupted`, and notify an active `IInterruptible` command. Idle polling sleep wakes promptly; an active command retains its normal completion and cleanup lifetime. `SIGUSR2` pauses the worker and emits `WorkerPausing`; `SIGCONT` resumes it and emits `WorkerResuming`. State changes precede event dispatch, and the supplied options retain their identity. A signal-triggered stop does not synthesize a second cancellation signal.

Registration uses .NET `PosixSignalRegistration` and suppresses default signal handling while the subscription is active. Dispose it before releasing the worker scope. Registration is process-wide and explicit; ordinary `DaemonAsync` calls do not install global handlers in an embedding application. Only one daemon can run on a worker instance at a time. Hosts on Windows use daemon cancellation; `ListenForSignals` requires Linux, macOS or FreeBSD. The native signal numbers for `SIGUSR2` differ by platform.

Callbacks run on runtime signal threads and must complete promptly. Command interruption callbacks, event listeners and exception reporters must support concurrency. Callback errors are sent to the worker exception reporter; a reporter that throws can terminate the process. Registration failure releases handlers already acquired. Disposal unregisters handlers once and ignores callbacks arriving after disposal.

The focused Windows worker run passes 43 tests. The Linux queue/process partition passes 116 tests and fresh-package verification. Seven isolated package-consumer children verify all three graceful shutdown signals on both idle and active-job workers, pause/resume delivery, acknowledgement/event order, idle wakeup, and restoration of native termination after disposal. Child processes are killed and awaited on failure. macOS and FreeBSD mappings are implemented but have not received the Linux runtime verification. The full local merge gate remains required before merge. Hosted-service integration remains separate work.
