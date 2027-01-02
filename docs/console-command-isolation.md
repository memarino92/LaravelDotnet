# Command isolation

Implement `IIsolatable` on a `Command` to add the optional-value `--isolated` option. The command runs normally without the option unless its `Isolated` default enables isolation.

```csharp
sealed class ImportUsers : Command, IIsolatable
{
    protected override string Signature => "users:import {account}";
    public string IsolatableId() => (string)Argument("account")!;
    public TimeSpan IsolationLockExpiresAt() => TimeSpan.FromMinutes(10);

    protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken)
    {
        // Import this account's users.
        return ValueTask.FromResult(0);
    }
}
```

`users:import example --isolated` acquires a mutex before calling the handler. If another instance holds that mutex, the handler is skipped and the command writes `The [users:import] command is already running.` as a comment. The default blocked exit code is zero; override `IsolatedExitCode` or pass a numeric value such as `--isolated=12`. Numeric strings, decimal values and scientific notation follow the reference conversion; .NET command exit codes are 32-bit integers. A structured `--isolated` value of `false` explicitly bypasses isolation. Null and other non-false values enable it.

Override the protected `Isolated` property to set the option's default. Handler completion, exceptions and cancellation execute mutex cleanup in `finally`. As in Laravel, cleanup checks the current option value, and a failed acquisition returns without releasing the other instance's mutex. Command initialization and input validation happen before acquisition. The existing same-instance execution guard remains separate from isolation between different command instances.

Register console services with `AddLaravelConsole`. It registers the existing cache services and a scoped `ICommandMutex`; an application registration of `ICommandMutex` takes precedence. The default `CacheCommandMutex` uses `CacheStoreRegistry`. Its array-store adapter coordinates instances sharing that application cache in one process. Cross-process or distributed isolation requires an appropriate shared cache adapter or a custom `ICommandMutex`.

Mutex names are `framework` plus the platform directory separator plus `command-<name>`. An optional public `IsolatableId()` method appends `-<id>`; an explicitly null or empty ID still appends the separator. `IsolationLockExpiresAt()` can return a `TimeSpan`, `DateTimeOffset`, `DateTime` or numeric seconds. The default is one hour. The lock-provider path uses integer timestamp differences for intervals/deadlines; the repository path rounds deadline and interval TTLs up to seconds. Zero lock durations and past deadlines converted to zero become non-expiring locks, while non-positive repository TTLs fail to add an entry. Explicit null expiration follows each reference path.

`CacheCommandMutex.UseStore(name)` selects a named repository and returns the same mutex. Its alternate constructor accepts a resolver returning `ICommandMutexCache`, which supplies locking and atomic-add capabilities. `UsesLocks` selects the lock-provider path; adapters for stores such as Laravel's DynamoDB store should select the repository path even if their backend exposes locks. `ICommandMutexLock` retains nullable force-release results where the reference backend returns no value. The built-in `ArrayCommandMutexCache(repository, useLocks: false)` exercises the repository path against the existing array cache.

`Exists` preserves the pinned Laravel implementation's side effect: probing an absent mutex in the lock-provider path acquires a lease and leaves it held. Probing an existing mutex attempts release through a newly generated owner, leaving the existing owner's lease intact. Use `Forget` to force-release a mutex; do not treat `Exists` as a side-effect-free diagnostic.

The pinned reference is Laravel 13.45.0. Both original suites execute unchanged: `console-command-mutex` has eight tests / 22 assertions; `console-command-isolation` has four tests / four assertions. The deterministic fixture checks 180 storage lifecycle programs and 208 command-execution cases, plus CLR tests for naming, named stores, original execution scenarios and concurrent cancellation cleanup. The package consumer verifies default DI integration, real contention and lock release.
