# Failed-job maintenance

`AddLaravelFailedJobs(...)` registers the scoped `LaravelDotnet.Queue.Failed.FailedJobMaintenance` service alongside the retry APIs. It uses the configured provider and optional `TimeProvider`; the provider retains ownership of its storage and retention rules.

```csharp
var maintenance = services.GetRequiredService<FailedJobMaintenance>();
var exitCode = maintenance.Forget([failedJobId], Console.Out, cancellationToken);
maintenance.Flush(new FailedJobFlushOptions { Hours = 24, Queue = "mail" }, Console.Out);
maintenance.Prune(hours: 24, output: Console.Out);
```

`Forget` forwards each supplied ID unchanged, in order. It preserves duplicates and continues after missing records, returning one if any deletion reports false and zero otherwise. Provider exceptions propagate and stop iteration. IDs are enumerated once and the iterator is disposed on completion, exceptions or cancellation. Cancellation is checked before advancing to another ID. An empty sequence is a successful no-op; CLI hosts can enforce required argument validation before invoking the service.

`Flush` forwards nullable numeric `Hours` and nullable `Queue` options to the provider. `Hours = 0` remains an explicit zero, and a queue such as `"0"` remains a queue filter. Progress text follows Laravel's truthiness conventions, so those false-like option values can produce the generic success message even while the provider applies the supplied queue filter. A normal flush returns zero. Hosts can set `Prohibited = true` from their environment policy to print the native prohibition warning and return zero without calling storage.

`Prune` defaults to 24 hours of retention and passes the cutoff instant to `IPrunableFailedJobProvider.Prune`. A capable provider's deleted count is printed and the method returns zero. A provider without that capability reports its type name and returns one; its `Prune` method is not called merely because the base provider interface includes that member. Zero hours uses the current clock instant, subject to the provider's timestamp precision and boundary rules.

All methods accept an optional `TextWriter`; omitted output is suppressed. Cancellation prevents starting a storage call when already requested. Storage operations themselves use the provider's synchronous API. Exceptions retain their original behavior. These are host APIs; no Artisan executable or automatic cleanup schedule is installed.

The native `failed-job-maintenance` suite executes all four original `QueueForgetFailedCommandTest` methods, with strict configured provider expectations and original assertions. Eleven supplemental production command cases cover duplicate IDs, exceptions, flush filtering/prohibition, and pruning capability/cutoffs. CLR replay compares operation calls, exit codes and semantic console output. SQLite integration verifies actual removal and retention, and package verification exercises all three public operations against UUID-backed storage.
