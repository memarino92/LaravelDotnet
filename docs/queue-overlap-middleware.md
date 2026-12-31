# Prevent overlapping jobs

`WithoutOverlapping` holds a cache lease while a queued handler runs. Contending jobs are released by default; configure `DontRelease` to skip them instead.

```csharp
using LaravelDotnet.Queue.Middleware;

command.Through(new WithoutOverlapping("account:42")
    .ReleaseAfter(30)
    .ExpireAfter(120));
```

A lease is released in `finally`, including when an asynchronous handler throws. If the lease expires and another owner acquires it, the old handler's cleanup does not release the replacement lease. The middleware awaits downstream work and returns null, matching Laravel's overlap stage.

## Keys and options

The default key is `laravel-queue-overlap:{CLR full type name}:{key}`. `Shared()` removes the type component, allowing different command types to use the same lease. `WithPrefix` replaces the prefix. String-backed enums use `JsonStringEnumMemberName`; numeric enums use their underlying value, following other queue options.

If a command has a public parameterless `DisplayName()` method, its result is hashed with xxh128 in place of the type name. Shared keys bypass the method entirely. `GetLockKey(command)` exposes the resulting name.

The constructor accepts a key and numeric release/expiry seconds. Its object-valued overload accepts `(key, releaseAfter, expiresAfter, clock)` for dates and intervals. `ReleaseAfter` retains a numeric delay or date; `DontRelease` sets it to null. On contention, date delays convert to nonnegative integer seconds using the runtime `TimeProvider`.

`ExpireAfter(value, clock)` converts an integer, date, `CalendarInterval` or `TimeSpan` to seconds when the option is configured. Calendar intervals honor the date helper's timezone settings and calendar overflow conventions; fractional seconds include the current clock fraction before truncating to Unix seconds. Numeric negative expiries remain negative. Dates in the past clamp to zero; as in Laravel's array cache, zero means an indefinite lease rather than immediate expiry.

`Key`, `ReleaseDelay`, `ExpiresAfter`, `Prefix` and `ShareKey` expose the settings. The `ReleaseDelay` CLR property avoids colliding with the fluent `ReleaseAfter` method.

## Runtime cache services

The stage implements `IQueueMiddlewareWithServices`, which receives the execution scope's service provider from `CallQueuedHandler`. Only settings are captured in a serialized command; the cache store is resolved when the stage executes. Custom middleware can use the same interface to resolve runtime dependencies without copying those dependencies into snapshots.

The current implementation uses the registered `ArrayCacheStore`, supplied by `AddLaravelSyncQueue`/`AddLaravelCache`. These are process-local leases. Shared external cache stores and distributed workers remain subsequent queue/cache contracts. For direct calls, use `HandleAsync(command, next, services)` with the same registered store used by other contenders.

## Reference coverage

The `queue-overlap-middleware` fixture executes all seven original `WithoutOverlappingJobsTest` methods through the pinned queue handler and array cache. Recording wrappers observe keys, external acquisitions and job state while retaining native lock decisions. Additional native expiry cases cover dates, signed/scalar values, calendar months, inversion and fractional boundaries. CLR tests verify awaited ownership, replacement-owner protection, runtime date delays, async exceptions and captured settings using the shared runtime store.

Regenerate or check with `./tools/fixtures.ps1 -Suite queue-overlap-middleware -Php <pinned-php> [-Check]`.
