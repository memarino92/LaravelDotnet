# Rate-limit queued jobs

`RateLimited` applies a [named cache policy](named-rate-limits.md) to a queued command:

```csharp
using LaravelDotnet.Cache;
using LaravelDotnet.Cache.RateLimiting;
using LaravelDotnet.Queue.Middleware;

limiter.For<ImportAccounts>("imports", job => Limit.PerMinute(3).By(job.AccountId));
command.Through(new RateLimited("imports").ReleaseAfter(30));
```

The stage resolves the registered `RateLimiter` from the execution scope. `AddLaravelSyncQueue` includes that registration. String and enum policy names use the same naming convention as the cache registry.

An unknown policy, null result, empty collection or `Unlimited` passes through. A policy can return one `Limit` or multiple limits. Queue keys are MD5 identifiers of the policy name concatenated with each partition key, matching Laravel's queue namespace. Duplicate-window fallback keys are applied by the registry before middleware evaluation.

## Accounting and retry behavior

Every limit is checked before any admitted request is charged. If a window is full, other windows remain unchanged. Accepted work charges all windows before running the handler, so a handler exception still consumes that attempt. Async results and exceptions pass through.

A blocked job is released by default. An unspecified or falsey release delay uses `AvailableIn(key) + 3` seconds. `ReleaseAfter(0)` therefore uses the window-based delay. Set a nonzero delay or date for an explicit retry time; date conversion uses the runtime `TimeProvider`. `DontRelease` returns false, allowing the queued handler to delete a skipped job normally. Commands that are released must implement `IInteractsWithQueue`.

`LimiterName`, `ReleaseDelay` and `ShouldRelease` expose the stored options. A captured middleware instance stores these settings without the cache or policy registry, and resolves the current runtime limiter when executed. This is the CLR counterpart to Laravel's serialize/wakeup rebinding.

Definition `AfterCallback` and `ResponseCallback` metadata is not used by queue middleware. Queue admission always counts each accepted window and uses job release rather than HTTP responses. Current counters use the shared process-local array cache; distributed stores remain a separate contract.

## Reference coverage

The `queue-rate-limits` suite executes all fifteen original `RateLimitedTest` methods, including all cache mock expectations. The .NET replay checks stage and final job state, enum names, unlimited/conditional policies, multi-window counters, serialization and exact second/minute boundaries. The cache-mock test asserts only that the release delay is nonnegative, matching its original assertion rather than requiring the mock's missing-timer artifact; real-cache cases compare exact delays.

CLR integration tests cover async errors consuming the budget, current-runtime resolution after capture, pass-through variants, zero/date delays and skip behavior.

Regenerate or check with `./tools/fixtures.ps1 -Suite queue-rate-limits -Php <pinned-php> [-Check]`.
