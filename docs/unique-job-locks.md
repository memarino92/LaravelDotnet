# Unique job locks

`LaravelDotnet.Bus.UniqueLock` acquires owner-aware command leases using an `ArrayCacheStore`. `AddLaravelSyncQueue` registers this singleton and aliases the default `IUniqueJobLock` release service to the same instance. Existing custom release-service registrations are preserved.

```csharp
var locks = services.GetRequiredService<UniqueLock>();
if (locks.Acquire(command))
    services.GetRequiredService<BusDispatcher>().Dispatch(command);
```

`Acquire` returns false for an active duplicate. On success, a `Queueable` command receives the lock owner token. Queue handlers release successful unique jobs and apply the existing until-processing/failure rules. Direct bus dispatch does not automatically acquire a unique lock. Automatic acquisition belongs to pending dispatch, which remains further work.

Keys follow `laravel_unique_job:<name>:<id>`. A public `DisplayName()` is hashed using xxh128; otherwise the CLR full type name substitutes for the PHP class name. `UniqueId()` or a public `UniqueId` property/field supplies the suffix. `UniqueLock.GetKey` exposes this calculation.

A public `UniqueFor()` takes precedence over `[UniqueFor(seconds)]` and public property/field configuration. Attribute/property precedence follows other queue options, including inherited attributes and explicit child properties. Zero duration never expires. `UniqueVia()` can return another array store or cache repository; null uses the injected store. This store is in-process; distributed drivers remain further work.

`Release` restores an owner-aware lock when a nonempty owner is present. A stale owner cannot remove a newer lease. Without an owner it force-releases the key, matching Laravel. Configuration method exceptions retain their original identity.

The pinned `unique-job-locks` fixture executes native Laravel `UniqueLock` with the real array store and a controlled Carbon clock. CLR replay checks duplicate acquisition, expiry and stale-owner release for zero, one and five seconds. Additional CLR tests cover exact expiry boundaries, duration precedence, alternate stores, display names, configuration failures and synchronous queue release.
