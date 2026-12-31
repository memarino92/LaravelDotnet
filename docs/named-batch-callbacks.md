# Durable named batch callbacks

Use `BatchCallback.Named(key)` to store a stable callback reference in the default PHP options codec. Register the handler in every application instance that processes those batches:

```csharp
var callbacks = new BatchCallbackRegistry()
    .Register("imports.progress", provider =>
        (Action<Batch>)provider.GetRequiredService<ImportProgress>().Handle);
services.AddSingleton(callbacks);
services.AddScoped<ImportProgress>();
services.AddLaravelBatches();
```

Dispatch from an executing service scope:

```csharp
var pending = new PendingBatch(scope.ServiceProvider, jobs)
    .Progress(BatchCallback.Named("imports.progress"));
```

Register an open SQLite connection and construct `SqliteBatchRepository` with its `services` argument, as described in [pending batches](pending-batches.md). Keep the default `PhpBatchOptionsSerializer` for durable named references.

Only the case-sensitive, nonempty key is stored. No handler delegate, captured closure, service provider, method name or assembly identity is persisted. Reopening the database in a new application resolves the handler registered there. Keep keys stable or register aliases while migrating old batches.

## Registration and execution

`BatchCallbackRegistry.Register(key, delegate)` registers a handler directly. `Register(key, factory)` receives the current executing service provider and returns the handler; use it for scoped dependencies. Registration replaces an existing key. Factories run at invocation time.

`AddLaravelBatches` registers the concrete registry and its `IBatchCallbackRegistry` alias while preserving earlier application registrations. A custom registry implements `Resolve(key, services)`. Handlers support the same zero/batch/batch-and-error arguments and Task/ValueTask completion as other batch callbacks.

Named references work with `Before`, `Progress`, `Then`, `Catch`, `Finally` and `AllowFailures`. Invocation retains Laravel's callback ordering and failure reporting. An unknown key or handler factory error is reported through `IQueueExceptionReporter`; the batch continues with subsequent callbacks, following the existing callback failure contract. Store per-batch inputs as ordinary options and read them from the supplied batch.

## Storage

The default codec writes a PHP object data envelope in the reserved `LaravelDotnet\Bus\NamedBatchCallback` format containing one `name` string. Reading that known envelope creates a named reference; it does not activate CLR types. Other PHP object envelopes remain data. Malformed named references throw `InvalidDataException`.

Named callback lists read back as PHP arrays. Pending-batch accessors and fake job addition consume their values rather than key/value pairs. Ordinary option serialization remains byte-for-byte compatible with the existing PHP codec, including cycles, aliases, binary keys and object property keys. The conversion uses an iterative graph walk.

Unnamed CLR delegates still require the explicit process-local `ManagedBatchOptionsSerializer` or an application codec. Named references supply durable handler identity, rather than serializing arbitrary CLR code or closure state. They also work with managed snapshots. Worker/transport persistence remains a separate queue contract.

## Verification

The durable callback tests replay the eight native function-callback accounting sequences from `batch-dispatch`, using the default PHP codec. File-backed tests close the original application and connection, reopen the database and verify that execution uses the new application's scoped handler. Further tests cover deterministic encoding, unchanged ordinary graphs, deep references, malformed envelopes, custom registries and missing-key reporting. The `batch-job-references` fixture includes a keyed-array fake job case.
