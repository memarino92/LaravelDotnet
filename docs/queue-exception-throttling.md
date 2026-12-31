# Throttle repeated job exceptions

`ThrottlesExceptions` shares a failure budget through the runtime cache limiter. Successful work clears that budget. After the configured number of failures, subsequent jobs are released without running the handler until the window expires.

```csharp
using LaravelDotnet.Queue.Middleware;

command.Through(new ThrottlesExceptions(maxAttempts: 3, decaySeconds: 600)
    .By("external-service")
    .Backoff(2)
    .Report());
```

The defaults are ten failures in 600 seconds. `Backoff` is measured in **minutes**; decay and resulting release delays are seconds. An exception below the threshold increments the failure count and releases with the configured backoff, initially zero. A blocked job uses `AvailableIn(key) + 3` seconds. The stage awaits async handlers and clears the counter only after successful completion.

## Select failures and terminal actions

`When((exception, limiter) => bool)` selects errors that should be throttled. A false result rethrows the same exception without reporting, charging or releasing it.

`DeleteWhen(typeof(SomeException))` and `FailWhen(typeof(SomeException))` match derived exception types. Both also accept `Func<Exception, bool>` predicates and accumulate rules. On a selected error, reporting runs first, then delete rules, then fail rules. A terminal action does not charge the failure budget. If neither matches, the stage records the failure and releases it.

`Backoff(exception => minutes)` computes a delay from the original exception. `Report()` reports every selected error; `Report((exception, limiter) => bool)` filters reporting. Reporter and predicate exceptions propagate through the normal queue failure path.

## Keys and reporting services

The default cache key is `laravel_throttles_exceptions:` followed by xxh128 of the CLR full command type name. A public parameterless `DisplayName()` supplies the hash input when present. `By(key)` uses a literal nonempty, nonzero key instead. `ByJob()` uses the attached job's payload `Uuid`; an explicit truthy key takes precedence. `WithPrefix` replaces the prefix exactly. `GetKey(command)` exposes the result.

`QueueJob.Uuid` is the payload identifier, separate from the driver `Id`. `ByJob` requires an attached queue context. A fake without a UUID has an empty UUID suffix, matching Laravel.

The stage resolves the current `RateLimiter` and optional reporting dependency at execution time. `AddLaravelSyncQueue` registers `IQueueExceptionReporter`, backed by standard `ILogger` error logging, while preserving an earlier custom registration. Replace that service to integrate application reporting. Reporting is opt-in on each middleware instance.

Commands normally implement `IInteractsWithQueue`. Public synchronous `Release`, `Delete` or `Fail` methods can override those interactions; their return value passes through the stage. This also supports direct middleware tests with lightweight command doubles. Normal successful execution returns null.

Captured middleware includes its settings and rule delegates without copying runtime cache or reporter services. Current counters are process-local array-cache windows; distributed variants remain further contracts.

## Reference coverage

The `queue-exception-throttling` fixture executes all twelve original `ThrottlesExceptionsTest` methods. It retains their assertions, observes real limiter decisions and replaces only the exception-reporting boundary. Anonymous PHP class identities are normalized in recorded key metadata so temporary paths do not affect regeneration; native key/count assertions still run. Portable key cases independently cover the hash formula, prefix, explicit key and UUID precedence.

CLR tests cover async backoff/error identity, filtering, reporting/delete/fail order, captured delegates, runtime services and default logging.

Generate or verify with `./tools/fixtures.ps1 -Suite queue-exception-throttling -Php <pinned-php> [-Check]`.
