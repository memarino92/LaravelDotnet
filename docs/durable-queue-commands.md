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

`Capture(command)` immediately stores the encoded state in an immutable string envelope containing format `laraveldotnet-command-v1`, alias and data. `Decode(body)` uses that envelope and a newly configured registry; it never resolves a CLR type name from payload text. Each snapshot.Restore() runs the decoder again, so standard JSON schemas create independent instances on repeated restore. Custom decoder behavior belongs to the application. No original command instance, snapshot cache or process-local token is needed.

DatabaseQueue now implements IQueue. `PushCommand`, `LaterCommand` and `BulkCommands` are the explicit object APIs; the IQueue methods forward to them. Distinct names preserve the named-handler API's data/null semantics. Mixed string/object bulk commands use one database insert and honor each object's Delay property/attribute. An unregistered command causes payload preparation to fail before any rows are inserted. Submission events and payload hooks use the same path as named jobs; object data hooks run before final commandName/body substitution. The data.batchId field is copied from the command.

`Tries`, `Timeout`, `MaxExceptions`, `Backoff`, `FailOnTimeout` and `CountCrashesAsExceptions` attributes supply object payload metadata. A property declared on a derived class overrides an inherited attribute, while an attribute on the property's own class wins over its default value. Backoff becomes a comma-separated string; parameterless Tries/Backoff methods take precedence. Metadata is recorded for worker policy; this feature does not itself implement the worker loop or timeouts.

Consumers call `Pop`, then `RestoreCommand(job)`, and can pass the returned snapshot to CallQueuedHandler.CallAsync with their service provider. That handler executes middleware/bus handling and existing completion logic. Alternatively, [Worker iterations](queue-worker.md) provide polling and retry/failure policy. The package verifier writes a command into a file-backed queue, starts a separate .NET process with a fresh registry, and verifies handling and deletion. Applications own job scopes and daemon lifetime management.

Delegate submissions through PushCommand, LaterCommand and BulkCommands are wrapped in CallQueuedClosure, matching the bus/chain wrapper. They require an explicit registered schema for CallQueuedClosure. Such a schema must validate which callback it encodes and persist the state needed by its application-owned decoder. The reference case uses a schema for one known static return-zero callback and rejects every other callback; it does not serialize arbitrary captured delegates. Delayed and bulk closures restore through a fresh registry and execute through CallQueuedHandler in the tests.

New object payloads identify their handler as `LaravelDotnet.Queue.CallQueuedHandler@CallAsync`. RestoreCommand also accepts the previous `LaravelDotnet.Queue.Command` marker so already persisted registered-schema payloads remain readable. This compatibility does not convert process-local diagnostic snapshot bodies into durable schemas.

See [database queue transactions](database-queue.md#transactions-and-after-commit-submission) for after-commit submission. Built-in durable representations for closures, model identifiers, chain snapshots and batch callback graphs remain further port work. Applications can supply explicit schemas where appropriate; the default JSON registration does not claim Laravel's PHP serialization format or complete SerializesModels parity.
