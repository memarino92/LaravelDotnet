# Cache and rate limiting

## Storage and locks

On a memoized tag view, `GetOrElse(key, factory)` computes a fallback on a miss. `GetMultipleOrElse(keys, factory)` calls the factory once per distinct missing key. Each fallback belongs to that read, so the next lookup can supply a different one.

Memoized tagged reads and single-key mutations accept the same enum keys as live tagged caches. `memo.Tags("foo").Get(Entry.Name)` shares the memoized entry for that member's backing key.

On a memoized tag view, `Flush()` invalidates the selected tags and refreshes all tagged reads on the next lookup. Untagged memoized reads retain their values. `Clear()` clears the entire underlying store and its memoized tagged and untagged reads.

Use `Put`, `PutMany`, `Add`, `Touch`, `Forget`, `Increment`, and `Decrement` on a memoized tag view to update the underlying tagged entry. Each operation discards the affected memoized value, including a conditional add that finds an existing entry.

`memo.Tags("foo", "bar")` shares memoized reads for that ordered tag set. Use `Get` or `GetMultiple` to reuse results across calls, or `Many(defaultsByKey)` for per-key fallbacks. Misses are memoized independently of their fallbacks. Clearing a participating tag makes subsequent reads use its new namespace.

`CacheRepository.Get`, `Put`, `Touch`, and the typed getters accept enum keys using the same backing values as tagged caches. For example, touching an enum member annotated with `[JsonStringEnumMemberName("foo")]` updates the lifetime of the entry named `"foo"`.

Tagged reads, writes, counters, and bulk lookups accept enum keys. By default the key is the enum's integer value in decimal. Use `JsonStringEnumMemberName` on members to select string backing names. Bulk results expose the resolved string keys.

Read several keys from a tag set with `tagged.Many(keys)`. Use `tagged.Many(defaultsByKey)` for individual fallbacks or `tagged.GetMultiple(keys, fallback)` for a shared fallback. Results use the requested keys in input order.

`cache.Tags("votes").Increment("count")` and `Decrement("count", amount)` update a counter atomically within its tag set. A missing counter starts at zero. Clearing a participating tag invalidates the counter along with the other tagged values.

`cache.Tags("products", "featured")` creates a cache view for an ordered set of tags. Use `Put`, `PutUntil`, and `Get` on that view. Calling `cache.Tags("featured").Clear()` invalidates entries in every tag set containing `featured`. Untagged entries and disjoint tag sets keep their values.

Register `services.AddLaravelCache()` to share an in-memory `ArrayCacheStore` and `CacheRepository` across requests. Inject `MemoizedCacheStore` into a scoped service or endpoint to reuse reads for the current request. Each new service scope starts with an empty memoization dictionary.

`memo.Lock(name)` and `memo.RestoreLock(name, owner)` use the same leases as the underlying store. A lock acquired through one view can be released through another with its owner token. `memo.FlushLocks()` releases the store's leases independently of memoized reads.

Writes through a memoized store invalidate the affected local entries before updating the repository. This applies to `Put`, `PutMany`, `Touch`, `Increment`, `Decrement`, and `Forget`. Calling `Clear()` clears both the instance's memoized values and the underlying cache.

Create a memoized cache for one request or operation with `var memo = cache.CreateMemoizedStore()`. Its `Get` and `GetMultiple` methods share previously read values, including misses. Each instance has independent state. Later writes to the underlying repository become visible to a fresh instance.

`cache.Remember("menu", LoadMenu, value => LifetimeFor(value))` computes the expiration from the newly loaded value. On a hit, both callbacks are skipped. The same overload on `RememberWithWarmth` also returns whether the value was cached.

`cache.AddUntil(key, value, deadline)` writes a missing entry with an absolute expiration. `PutManyUntil(values, deadline)` applies one deadline to a batch. At or past the deadline, conditional adds return false and bulk writes remove the supplied keys.

`cache.GetMultiple(keys, fallback)` reads a batch and supplies the same fallback for each miss. `SetMultiple(entries, ttl)` accepts a sequence of key/value pairs and applies one lifetime to the batch. `DeleteMultiple(keys)` attempts every removal and returns true if all keys were removed.

Read and write entries with `cache["menu"]`. Indexer writes use `DefaultCacheTime`, initially one hour. Set it to a `TimeSpan` to change the lifetime of subsequent indexer writes, or to null for indefinite storage. A zero lifetime removes the entry.

`cache.Clear()` removes all cached entries. `cache.FlushLocks()` releases every lease held in the store. The array-backed repository reports `SupportsFlushingLocks` because it tracks leases independently of cached values.

`cache.Integer("count")` and `cache.Float("ratio")` read numeric values and accept numeric strings validated for the requested type. Both support a fallback on cache misses. A fractional string such as `"1.5"` is valid for `Float` and throws `ArgumentException` for `Integer`.

`cache.String("title")`, `cache.Boolean("enabled")`, and `cache.Array("settings")` read typed values. Each accepts a fallback for a cache miss. A missing value without a fallback or a value of the wrong type throws `ArgumentException`. Array reads return a copied map with string keys.

`await cache.WithoutOverlappingAsync("report", GenerateReportAsync)` runs a callback while holding a named store lock, returns its result, and releases the lock when the callback finishes. The default wait is ten seconds. Set `waitFor` to zero for a single acquisition attempt or set `lockFor` to expire the lease after a chosen duration.

`LaravelDotnet.Cache.ArrayCacheStore` stores values by reference within one process. Share an instance across requests to share its entries. Pass a `TimeSpan` to `Put` or `Touch`, or use `Forever` for a value without a deadline. Keys are literal strings, including dots. `Many` includes a null for every missing key. `Increment` and `Decrement` update counters atomically and retain a live entry's expiration. Pass a `TimeProvider` to control time in tests. [Laravel array cache tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Cache/CacheArrayStoreTest.php)

Call `store.Lock("invoice:42", TimeSpan.FromSeconds(30))` to create a lock handle and `Acquire()` to try taking it. A zero duration holds the lock until release. A second handle can call `store.RestoreLock(name, ownerToken)` to refresh or release work on behalf of the original owner. The token applies to the same store instance. Cache entries and locks have independent lifetimes and flush operations.

Use `handle.TryRun(action)` to run work immediately if the lease is available. Use `await handle.BlockAsync(wait, async token => ...)` to wait for a lease, run the callback, and release it even if the callback throws. The overload without a callback transfers responsibility for release to the caller. Contention beyond the wait raises `TimeoutException`. Waiting supports cancellation.

Wrap the store in `new CacheRepository(store)` for Laravel's application-level cache behavior. With `Put`, omitting the lifetime stores the value indefinitely and passing zero removes it. `Add` writes a missing key, `Pull` reads and removes it, and `Remember("menu", lifetime, LoadMenu)` computes the value on a miss. `RememberWithWarmth` also reports whether the value was already cached. A cached null counts as a miss. [Laravel cache repository tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Cache/CacheRepositoryTest.php)

## Rate limiting

[Named rate-limit policies](named-rate-limits.md) add reusable definitions and enum-named registration to the same counter store.

Use `new RateLimiter(cache)` to track attempts across callers sharing the same store. `Hit(key, decaySeconds)` starts a fixed window on the first hit. `TooManyAttempts`, `Remaining`, and `AvailableIn` report its state. `Attempt(key, maxAttempts, callback)` checks the budget before running the callback and counts the attempt when the callback returns. The reference tooling regenerates the key translation table with Laravel's PHP implementation. [Laravel rate limiter tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Cache/CacheRateLimiterTest.php)

Attach one or more limits to an HTTP endpoint with `WithLaravelThrottle`. Share the limiter instance among endpoints that use the same budget. By default the budget is per authenticated name-identifier claim or remote IP address. Supply a partition function to key it by tenant or another application value.

```csharp
app.MapLaravelGet("/download", Download).WithLaravelThrottle(limiter,
    new HttpRateLimit("downloads", 3, 1), new HttpRateLimit("downloads", 50, 60));
```

Accepted responses include `X-RateLimit-Limit` and `X-RateLimit-Remaining`. When any window is full, the endpoint returns HTTP 429 with `Retry-After` in seconds and `X-RateLimit-Reset` as a Unix timestamp. The handler only runs for admitted requests. [Laravel throttle middleware tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Http/ThrottleRequestsTest.php)

To count only selected responses, set `CountWhen: response => response.StatusCode == 404` on an `HttpRateLimit`. The route runs before this predicate evaluates. Set `RejectionResponse` to return a custom `IResult` when that limit blocks the request.
