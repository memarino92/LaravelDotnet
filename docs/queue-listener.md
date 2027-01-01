# Queue listener

`QueueListener` runs an application-provided one-job worker entry point in a fresh process for each iteration. `QueueListenerOptions` extends the existing worker options with `Name` and `Environment`.

```csharp
var listener = new QueueListener(contentRoot, "dotnet", [workerAssemblyPath]);
listener.OutputHandler = output =>
    (output.Stream == QueueListenerOutputStream.StandardError ? Console.Error : Console.Out)
        .Write(output.Data);
await listener.ListenAsync("database", "emails",
    new QueueListenerOptions { Name = "email-worker", Environment = "Production" },
    cancellationToken);
```

The application executable must route the emitted `queue:work` arguments to its one-job worker, create a service scope, call `Worker.RunNextJobAsync` once and exit. Constructor prefix arguments can select a worker mode in a shared application executable. This API does not provide the framework's still-unported general console kernel or Artisan command discovery. Package verification supplies a real application worker route and proves durable job restoration and acknowledgement in a separate process.

The `queue-listener` fixture runs all five original `QueueListenerTest` methods without changing their bodies. It uses the actual Laravel Listener, ListenerOptions and WorkerOptions classes and Symfony Process command construction, with pinned source hashes. Import adapters observe constructed processes and supply scalar equality assertions. Original assertions run before executable/path placeholders and argument-vector canonicalization.

The two process-running cases retain the original configured process-run, parent-memory and stop doubles, including typed integer defaults and strict call counts. They do not spawn child processes. The other three cases construct real Symfony Process instances and assert command lines, working directories and timeout settings. The fixture records their original argument vectors so the .NET port can use `ProcessStartInfo.ArgumentList` without adopting shell quoting.

The implementation preserves these native contracts:

- Launching a worker with `queue:work`, an optional connection, `--once`, name, queue, backoff, memory, sleep, tries, optional force and optional environment, in native order.
- Applying the timeout to the child process rather than adding a timeout CLI option.
- Forwarding worker output, then checking the listener process's own memory and stopping at or above the limit.
- Repeated worker execution with optional rest between runs.

`MakeProcess` snapshots the executable argument vector, working directory and timeout. Arguments use `ProcessStartInfo.ArgumentList` with no shell; empty connections, spaces and literal shell characters stay separate arguments. A null connection is omitted. An empty environment is included. A zero timeout disables the child timeout; negative timeouts are rejected.

`QueueListenerProcess` creates and disposes a new owned child for each run, drains stdout and stderr concurrently, and serializes output callbacks. Output defaults to UTF-8; worker applications should set `Console.OutputEncoding` accordingly. A different decoder can be passed to the process definition. Nonzero child exits still reach the parent-memory check and do not by themselves stop listening.

Cancellation, process timeout and output-handler failure terminate the owned process tree and wait for exit before returning. The original output-handler exception is preserved. Worker entry points should keep their work in the foreground; detached daemons need their own host lifetime. The process tests verify actual parent/child termination, literal arguments, UTF-8, repeated runs, startup failure and draining full output pipes without a subscriber.

Parent memory is measured in MiB, using managed heap usage/committed heap by default, with an injectable measurement for application policies. The native inclusive comparison is retained, including zero and negative limits. This differs from the worker's separate zero-means-unlimited memory policy. `Stop()` permanently prevents another iteration and lets `ListenAsync` return; the application decides whether to exit. Cancel the token to interrupt a currently running child.

CLR replay covers all five captured methods. Package checks launch a fresh SQLite-backed worker, verify child PID identity, acknowledgement, both output streams and parent-memory stopping. The manual Linux queue profile includes listener tests/package delivery alongside Beanstalkd; the default local PR gate continues to run the entire suite.
