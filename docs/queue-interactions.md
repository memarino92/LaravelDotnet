# Job interactions

Implement `IInteractsWithQueue` on a command to receive the underlying `QueueJob` during synchronous execution. The extension methods operate on that context without requiring a base class:

```csharp
using LaravelDotnet.Queue;

public sealed class ProcessReport : IShouldQueue, IInteractsWithQueue
{
    public QueueJob? Job { get; set; }

    public void Handle()
    {
        if (this.Attempts() > 3) { this.Fail("Report could not be processed."); return; }
        this.ReleaseUsingBackoff();
    }
}
```

`Attempts()` returns one without a job. `Delete()`, `Release()` and `Fail()` are no-ops without a job, except that invalid failure arguments still throw. `Fail` accepts an exception, a message or null; messages become `ManuallyFailedException`. Existing exceptions retain their identity. `SetJob` attaches an existing context and returns the command.

`ReleaseUsingBackoff()` selects the comma-separated schedule entry for the current attempt, falling back to the final entry when the attempt is outside the schedule. Missing backoff releases immediately. Native integer-prefix conversion applies to each entry, including fractional and malformed text. The synchronous driver records release state without retrying inline.

`Release()` supplies zero delay; `Release(null)` preserves explicit null. `DateTimeOffset` and `DateTime` delays become nonnegative integer seconds from the current time, using Unix timestamp precision. Pass a `TimeProvider` as the second argument for deterministic execution. `CalendarInterval` values pass through unchanged, matching Laravel's interaction layer.

## Fake interactions

```csharp
var command = new ProcessReport().WithFakeQueueInteractions();
command.Release(30);
command.AssertReleased(30).AssertNotDeleted().AssertNotFailed();
```

`WithFakeQueueInteractions` replaces the job with a fresh `FakeJob`. No handler, failure callback or lifecycle event runs. The fake records deletion, release delay, failure exception and attempt count. A fake failure marks the job failed without deleting it. `AttemptCount` and `BackoffSchedule` support retry tests; `Id` is a stable UUID for each fake.

Assertions return the command and throw `QueueInteractionAssertionException` on failure, without a test-framework dependency. Use `AssertDeleted`, `AssertNotDeleted`, `AssertFailed`, `AssertNotFailed`, `AssertReleased` or `AssertNotReleased`. An omitted/null expected delay checks only that release occurred. Integral CLR widths compare as PHP integers; strings and floating-point values remain distinct.

`AssertFailedWith(message)` checks a manual failure. Pass an exception to check assignable type, `HResult` and message, or `typeof(SomeException)` to check type alone. Assertions require a fake context; otherwise they throw `InvalidOperationException` with `Queue interactions have not been faked.`

Two PHP runtime errors have explicit CLR adaptations: an expected exception with a null recorded failure produces an assertion failure, and `CalendarInterval` release assertions can compare printable CLR values rather than failing during PHP `DateInterval` string interpolation.

## Reference coverage

The `queue-interactions` fixture executes all five original `InteractsWithQueueTest` methods. Its small JMac adapter verifies the original failure predicate and expected call; it does not replace interaction behavior. Additional native sequences cover backoff values and attempts, null/invalid/manual failures, dates, intervals, fake reset and every interaction assertion. The replay checks state before and after each operation, return identity and errors. CLR tests cover live synchronous integration and exception identity/type assertions.

Generate or check with `./tools/fixtures.ps1 -Suite queue-interactions -Php <pinned-php> [-Check]`.
