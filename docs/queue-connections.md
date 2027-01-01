# Queue connections and dependency injection

Register the queue manager and default sync driver with `services.AddLaravelQueues()`. QueueManager and its resolved connection cache are scoped. Resolve QueueManager to select a connection, or IQueue to forward Push/Later/Bulk to the scope's default connection. Registration preserves an existing IQueue service and an explicitly configured BusOptions.QueueResolver.

The built-in `null` driver discards submissions. Select `options.DefaultConnection = "null"`, resolve `manager.Connection("null")`, or configure a named connection with driver `"null"`. See [null queue transport](null-queue.md).

For database queues:

```csharp
services.AddLaravelDatabaseQueue(
    provider => provider.GetRequiredService<ApplicationDatabase>().Connection,
    provider => new RegisteredQueueCommandCodec()
        .RegisterJson<SendInvoice>("send-invoice-v1"),
    name: "database",
    table: "jobs",
    defaultQueue: "invoices",
    afterCommit: true);
```

The database factory supplies an open application-owned DbConnection; the queue does not dispose it or create schema automatically. Provision the jobs repository explicitly using `((DatabaseQueue)manager.Connection("database")).CreateRepository()` or application migrations. The codec factory receives the current scoped service provider. Table, queue, retryAfter (default 60 seconds) and afterCommit map to database transport configuration. The driver is SQLite.

`AddLaravelDatabaseQueue` makes the named connection the default unless makeDefault is false. Multiple registrations retain separate database/codec factories. The named database connection is also available through GetRequiredKeyedService<IQueue>(name). Existing keyed sync registration remains available. Use manager.Connection(name) for the manager's canonical cached instance. Bus dispatch resolves named/default queues through the manager regardless of whether AddLaravelSyncQueue was called before or after manager registration; a custom bus resolver always takes precedence.

`Connection(name)` resolves lazily and caches by logical connection name. `Connected(name)` inspects the cache without resolving. Null, empty and string `"0"` select the default. `SetDefaultDriver` updates only the current manager scope. String-backed CLR enums use JsonStringEnumMemberName attributes, following the port's other queue options. Missing configurations/connectors and recursive factory resolution report InvalidOperationException. A failed factory is not cached and can be retried.

QueueManagerOptions.ConfigureConnection(name, driver, settings) and AddConnector(driver, factory) separate connection configuration from driver factories. AddConnection(name, factory) directly registers an application factory. Factories receive the scoped service provider; construct their queue with that provider. Queues implementing IQueueConnection receive their logical ConnectionName. Manager configuration is copied at scope creation; runtime AddConnector changes apply to unresolved connections in that scope. The built-in sync connector honors its after_commit setting. Resources returned by application factories retain their application's ownership policy.

QueueManager.CreatePayloadUsing registers the shared payload hook without resolving a default driver. Clear it with null when its asynchronous context no longer needs it. WhenJobRunsLongerThan accepts milliseconds or TimeSpan and invokes Action<QueueJob, double> for every JobAttempted whose non-null duration strictly exceeds the threshold. Callback durations are milliseconds; registration does not resolve a connection.

`Before`, `After`, `ExceptionOccurred`, `Looping`, `Failing`, `Starting` and `Stopping` register typed callbacks on the manager's event dispatcher. Each accepts an `Action<TEvent>` or `Func<TEvent, object?>` for its corresponding job/worker event. Registration does not resolve a connection. Callback responses and exceptions follow normal event propagation; returning false from a `Looping` callback vetoes that worker iteration. Registrations belong to the current dispatcher scope.

```csharp
manager.Before(job => logger.LogInformation("Processing {Name}", job.Job.ResolveName()));
manager.Looping(loop => maintenanceMode ? false : null);
manager.Stopping(stop => logger.LogInformation("Worker stopped: {Reason}", stop.Reason));
```

Failure storage attaches once per scoped dispatcher when configured through AddLaravelFailedJobs, so resolving sync and database queues together does not duplicate failure records. Database payloads capture QueueDispatchContext hidden fields when queue services are supplied. This supports owner-aware unique-lock release if registered model restoration fails before a command can be reconstructed.

Registered database queues receive both database transaction tracking and the existing ambient IQueueTransactions adapter. An active tracked DatabaseTransactions on the connection takes precedence; the ambient adapter is used when no tracked database transaction is active. Each mechanism's rollback/commit policy remains as documented in [database queues](database-queue.md). This does not enlist SQLite automatically in distributed transactions.

The reference fixture executes all eight unchanged QueueManagerTest methods. Native container identity is asserted before normalization to CLR service-provider identity. The payload-hook observation is replayed through a real database payload. Additional CLR tests cover failed/recursive resolution, duration boundaries, scoped caches/defaults, registration order, custom resolvers, multiple databases, failure listener deduplication and missing-model unique cleanup. The packaged consumer verifies bus submission, handling and connection caching through the NuGet package.

The same fixture additionally records seven lifecycle-hook observations against production QueueManager/Dispatcher, including callback identity, response preservation, looping veto and connection-free registration. These are production observations rather than additional upstream unit methods. CLR integration tests run successful and failing jobs through a real SQLite daemon using the manager hooks.

See [queue pausing](queue-pausing.md) for signals and events, and [worker iterations](queue-worker.md) for consumption/retry policy. Remaining QueueManager convenience APIs are further port work. These checks do not establish complete manager/worker parity.
