# Durable command schemas

`RegisteredQueueCommandCodec` implements IQueueCommandCodec and IQueueCommandSerializer. Applications register stable aliases and serialization contracts before submitting or restoring commands:

```csharp
var codec = new RegisteredQueueCommandCodec()
    .RegisterJson<SendInvoice>("send-invoice-v1");
var queue = new DatabaseQueue(connection, codec: codec);
queue.CreateRepository();
queue.PushCommand(new SendInvoice { InvoiceId = 42 }, "invoices");
```

`RegisterJson<T>` uses System.Text.Json public serialization contracts and accepts JsonSerializerOptions, copied and frozen at registration. It does not automatically capture private fields, model identifiers, delegates or arbitrary CLR graphs. Configure an explicit contract for the command's persistent state. Unsupported JSON values fail before insertion. Existing process-local QueueCommandSerializer snapshots remain available for synchronous dispatch and are not used as durable bodies.

For private state, model identifiers or application-specific representations, `Register<T>(alias, encode, decode)` accepts Func<T, JsonElement> and Func<JsonElement, T>. The application owns schema compatibility and any service/model lookup performed by decode. Use a new alias or a compatible decoder when changing a stored schema. Registering an alias or CLR type twice fails. Unknown types, aliases and format versions fail explicitly. Decoders must return a non-null instance of exactly the registered type.

`Capture(command)` immediately stores the encoded state in an immutable string envelope containing format `laraveldotnet-command-v1`, alias and data. Queueable commands also carry framework-owned queue options and nested registered chain envelopes. `Decode(body)` uses that envelope and a newly configured registry; it never resolves a CLR type name from payload text. Each snapshot.Restore() runs the decoder again, so standard JSON schemas create independent instances on repeated restore. Custom decoder behavior belongs to the application. No original command instance, snapshot cache or process-local token is needed.

DatabaseQueue now implements IQueue. `PushCommand`, `LaterCommand` and `BulkCommands` are the explicit object APIs; the IQueue methods forward to them. Distinct names preserve the named-handler API's data/null semantics. Mixed string/object bulk commands use one database insert and honor each object's Delay property/attribute. An unregistered command causes payload preparation to fail before any rows are inserted. Submission events and payload hooks use the same path as named jobs; object data hooks run before final commandName/body substitution. The data.batchId field is copied from the command.

`Tries`, `Timeout`, `MaxExceptions`, `Backoff`, `FailOnTimeout` and `CountCrashesAsExceptions` attributes supply object payload metadata. A property declared on a derived class overrides an inherited attribute, while an attribute on the property's own class wins over its default value. Backoff becomes a comma-separated string; parameterless Tries/Backoff methods take precedence. Metadata is enforced by the worker retry and timeout policies described in the worker guide.

Consumers call `Pop`, then `RestoreCommand(job)`, and can pass the returned snapshot to CallQueuedHandler.CallAsync with their service provider. That handler executes middleware/bus handling and existing completion logic. Alternatively, [Worker iterations](queue-worker.md) provide polling and retry/failure policy. The package verifier writes a three-command chain into a file-backed queue, starts a separate .NET process with a fresh registry, and verifies restoration, queue routing, execution order and deletion. Applications own job scopes and daemon lifetime management.

Delegate submissions through PushCommand, LaterCommand and BulkCommands are wrapped in CallQueuedClosure, matching the bus/chain wrapper. They require an explicit registered schema for CallQueuedClosure. Such a schema must validate which callback it encodes and persist the state needed by its application-owned decoder. The reference case uses a schema for one known static return-zero callback and rejects every other callback; it does not serialize arbitrary captured delegates. Delayed and bulk closures restore through a fresh registry and execute through CallQueuedHandler in the tests.

New object payloads identify their handler as `LaravelDotnet.Queue.CallQueuedHandler@CallAsync`. RestoreCommand also accepts the previous `LaravelDotnet.Queue.Command` marker so already persisted registered-schema payloads remain readable. This compatibility does not convert process-local diagnostic snapshot bodies into durable schemas.

See [database queue transactions](database-queue.md#transactions-and-after-commit-submission) for after-commit submission. Built-in durable representations for arbitrary closures and automatically captured model identifiers remain further port work. Chained batches and named callback graphs are supported as described below. Applications can supply explicit schemas where appropriate; the default JSON registration does not claim Laravel's PHP serialization format or complete SerializesModels parity.

## Durable chains

RegisteredQueueCommandCodec captures Queueable.Chained recursively using the same registered type/alias schemas. Standard JSON contracts omit the framework Chained interface property; snapshots are stored as nested durable envelopes instead. Every nested job type must be registered. Missing nested schemas fail before insertion, including bulk submission. Captured bodies are immutable and work with a newly configured codec in another process. The same mechanism preserves chains created through PendingDispatch, PendingChain and runtime AppendToChain/PrependToChain.

The framework envelope preserves connection/queue, chain defaults, typed delay, commit choice, message group, unique/debounce owners and explicit option overrides. Supported delays include numeric values, strings, booleans, DateTime, DateTimeOffset and TimeSpan. Unsupported CLR delay types fail explicitly. Custom Register encode/decode contracts still own command-specific state, middleware and delegates; the envelope supplements those contracts with framework routing and chain state. Existing v1 bodies without the optional queueable envelope remain readable.

Named catch callbacks use ChainCatchCallback.Named(name), stored as stable names in the framework envelope. Register consuming handlers or DI factories with ChainCatchCallbackRegistry (or IChainCatchCallbackRegistry); AddLaravelBus installs a default registry without replacing a custom implementation. Resolution happens in the consuming scope and async callbacks are awaited before the command's Failed hook. Unknown names and callback failures propagate. A custom schema can still encode and restore other application-owned callbacks; default JSON registration rejects unnamed or multicast delegates. This does not serialize arbitrary closures or captured application scopes. Nesting is bounded and unknown nested aliases fail without loading payload-supplied CLR type names.

```csharp
services.AddLaravelQueues();
// Configure the application registry before consuming jobs:
provider.GetRequiredService<ChainCatchCallbackRegistry>()
    .Register("invoice-failed", consuming =>
        (Func<Exception?, Task>)(error => consuming.GetRequiredService<InvoiceFailures>().NotifyAsync(error)));
provider.GetRequiredService<BusDispatcher>().Chain(new object[] { first, second })
    .Catch(ChainCatchCallback.Named("invoice-failed"))
    .Dispatch();
```

Handler factories must resolve scoped services from the supplied consuming provider. The stored callback placeholder captures only its name. For direct calls outside a worker, supply that provider to Queueable.InvokeChainCatchCallbacks(error, provider); invoking a named placeholder without a provider fails explicitly. The separate-process package check also verifies a later job's failure invokes its inherited named callback before Failed and prevents the remaining chain from executing.

ChainedBatch forwards inherited named catch callbacks using its runtime service provider. A disallowed batch failure invokes the chain callback and prevents continuation; an allowed failure continues without invoking that chain callback. Registered schemas now provide a built-in representation for chained batches with registered jobs and named callbacks.

## Encrypted commands

Commands may implement `IShouldBeEncrypted` to encrypt their complete registered-codec body with the application's `IEncrypter`. Restoration uses the consuming scope and supports existing key rotation. See [encrypted queue commands](encrypted-queue-commands.md) for configuration, payload metadata and separate-process verification.

## Durable batches

ChainedBatch uses the built-in `laraveldotnet.chained-batch-v1` alias when an application has not supplied its own schema for that type. Register every application job type; the wrapper, nested batches and arrays of chained batch jobs are encoded by the framework. The built-in representation preserves batch name, options, batch ID, jobs and queue/chain state. The reserved alias cannot be assigned to another schema. Applications can still register ChainedBatch under their own alias with a custom contract.

Batch options use PhpBatchOptionsSerializer and stable BatchCallback.Named references. Unnamed delegates require an explicit application representation and fail before insertion with the default codec. Internal continuation and chain-catch handlers use reserved `laraveldotnet.chain.*.v1` callback names and persist their state in batch options; they do not capture a service provider or depend on a process-local snapshot token. Consumers need AddLaravelBatches, a batch repository and queue connection configuration. IQueueCommandCodecProvider exposes a transport's codec so a later worker can decode the continuation using that connection; DatabaseQueue implements it. An explicitly registered IQueueCommandCodec can serve standalone consumers.

The batch repository and database queue share the tracked connection transaction. Counter changes and inserts roll back together, nested savepoints preserve outer work, and after-commit job submissions run only after the enclosing transaction commits. Explicit repository rollback aborts its complete repository transaction unit.

All 34 original JobChainingTest worker/integration methods now execute against Laravel's SQLite queue/daemon and replay through CLR workers. Together with the nine original builder methods, all 43 methods in that class are covered. Package verification separately starts one child to persist a batch's jobs and continuation, exits it, then starts another child to finish the batch and execute the remaining chain.
