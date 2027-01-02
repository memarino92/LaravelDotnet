# Manual command failure

`Command.Fail()` throws `ManuallyFailedException` with `Command failed manually.`. Supplying a message uses that message; supplying an exception throws the same instance and retains its existing stack information.

```csharp
protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken)
{
    if (!File.Exists("input.csv"))
        Fail("Could not open [input.csv]");

    return ValueTask.FromResult(0);
}
```

The method is marked `DoesNotReturn`. It accepts null, messages, scalar/string-convertible values or an `Exception`; unsupported objects are rejected. Null means the default message, while an empty string remains empty. `ManuallyFailedException` has the usual message/inner-exception constructors, and its parameterless constructor has an empty message, matching the native exception type.

When a handler throws `ManuallyFailedException` or a subclass, the command boundary renders its message through `OutputComponents().Error` and returns status 1. The message receives the component's punctuation, bracket highlighting and relative-path transformation. Normal verbosity filtering applies, including hidden output under quiet or silent thresholds. Async handlers follow the same path.

Other exception types propagate to the caller with identity preserved. A manual failure from initialization also propagates: initialization occurs outside Laravel's handler failure boundary. Nested command calls receive the failed command's status and may continue execution. Isolation cleanup runs in `finally`, even if rendering the error throws; a failed mutex acquisition still follows its existing blocked-command behavior.

The reference is Laravel 13.45.0. All four original `CommandManualFailTest` methods run unchanged through `tools/test-native-framework.ps1 -Suite console-manual-failure` with eight assertions. The deterministic fixture covers 768 execution observations across failure kinds, messages, output modes and isolation, plus five direct conversion observations. CLR integration checks cover the original direct failures, original stack retention, application failure status, nested calls and cleanup after an output exception. The package consumer exercises repeated isolated failure and exception identity.

`tools/test-port.ps1` now prints a total computed from accepted TRX reports after verifying the expected report count. This keeps current test totals tied to the local gate's evidence.
