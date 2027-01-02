# Console process helper

`ConsoleProcessHelper` runs an `IConsoleProcess` capability, retains raw stdout/stderr in a `ConsoleProcessResult`, and applies the pinned Symfony process-helper diagnostic rules.

```csharp
var process = new ConsoleProcess("dotnet", new[] { "--version" }, timeout: TimeSpan.FromSeconds(30));
var result = await new ConsoleProcessHelper().MustRunAsync(output, process,
    error: "Unable to read the SDK version", cancellationToken: cancellationToken);
Console.Write(result.StandardOutput);
```

`ConsoleProcess` is an immutable, reusable argv definition. Each run owns a fresh child process and drains both streams. Arguments are passed through .NET's `ProcessStartInfo.ArgumentList`; no shell is invoked. Its `CommandLine` is a quoted display string, not an executable shell script. Working directory, timeout and output encoding can be configured. Hosts can implement `IConsoleProcess` to integrate another runner; callbacks must finish before that run returns. A result retains the original command capability, exit code and captured text. `IsSuccessful` means exit code zero.

By default, very-verbose/debug output receives `RUN` / `RES` diagnostic lines. Debug output additionally receives escaped `OUT` / `ERR` chunks. A custom verbosity threshold controls start/result lines. User callbacks receive the original unescaped chunks at every verbosity level. Callback chunk boundaries and cross-stream ordering depend on the runner. Optional error text appears only for a nonzero result. A supplied `ConsoleOutput` routes diagnostics to its error channel; ordinary outputs retain their own destination. Captured result streams are independent of diagnostic filtering.

`RunAsync` returns nonzero results. `MustRunAsync` throws `ConsoleProcessFailedException` after formatting that result; its `Result` property preserves the exit code and streams. Startup failures, cancellation, timeouts, writer failures and callback exceptions propagate. Pre-cancelled runs produce no output or child. The concrete runner kills and waits for its owned process tree on cancellation, deadline or callback failure; it disposes process handles and drains read tasks before returning. It reuses the queue listener's tested process runner. Formatter state is removed in `finally` after each run while color allocation continues across runs.

Output callbacks and formatter access are serialized per helper instance. Captured streams live in memory for the result, so choose command output sizes appropriate for the host. Writers remain caller-owned. The native process-helper fixtures use an injected process capability to make chunk order deterministic; the original PHP tests also run unchanged. CLR integration tests execute the shared child fixture to verify literal argv, both streams, reuse, flood draining, error identity, deadlines, cancellation and process-tree cleanup.
