# Encrypted queue commands

Implement `IShouldBeEncrypted` on a queued command, or expose a truthy public `ShouldBeEncrypted` property/field. The interface takes precedence over a false property. Register the application's encrypter in the same service configuration as its queues:

```csharp
services.AddLaravelEncryption(new Encrypter(keyBytes, "aes-256-gcm"));
services.AddLaravelDatabaseQueue(connectionFactory,
    _ => new RegisteredQueueCommandCodec().RegisterJson<InvoiceJob>("invoice-v1"));

public sealed class InvoiceJob : IShouldQueue, IShouldBeEncrypted
{
    public string InvoiceId { get; set; } = "";
    public void Handle() { /* process the invoice */ }
}
```

`keyBytes` comes from application configuration or a secret store. Producers and consumers need compatible keys and ciphers. Existing `Encrypter.PreviousKeys` supports jobs written before a key rotation. Direct `DatabaseQueue` construction accepts an optional `encrypter` argument; normal DI configuration resolves `IEncrypter` from the queue's scope. Execution and failure restoration prefer the consuming service provider's encrypter.

The registered codec captures the command first, then the existing encrypter encrypts that complete body. Restoration decrypts before decoding through registered aliases. Payload-supplied type names never activate CLR classes. Plain commands and earlier unencrypted payloads keep their existing representation. As in Laravel, a marked command remains unencrypted if no encrypter is registered at submission time; register the service wherever encrypted jobs are produced. An encrypted payload cannot be restored without an encrypter. Decryption and codec failures propagate before handler execution.

Only `data.command` is encrypted. Routing, type/display names, retry policies, timestamps, batch IDs and other payload metadata remain visible, matching Laravel's boundary. CLR payloads add `data.commandEncrypted: true` to identify encrypted command bodies without guessing the format of application codecs. This field is reserved by the framework and is written after payload hooks. The encrypted bytes contain the CLR codec body rather than a serialized PHP job; native PHP object payloads are not executable CLR commands.

Synchronous queues encrypt their public command body too. Their captured managed snapshot remains in memory, and restoration authenticates/decrypts the body before using that state. This preserves managed models, reference identity and scoped restoration without claiming that managed snapshots are durable. Failure hooks restore through the same encryption path. String handlers and raw payload submissions retain their existing behavior.

The pinned `encrypted-queue-commands` fixture executes all four original `JobEncryptionTest` methods unchanged. Its adapter supplies the application container and real SQLite schema; production dispatch, encryption and queued handlers run. Original assertions and expected exception type/message checks execute before recording. CLR replay covers each observation, with additional managed sync, property selection, missing/incorrect keys, rotation, fresh codecs and encrypted failure restoration tests. Package verification writes to SQLite, closes the producer, and starts a separate consumer process with a fresh registry and rotated key to restore and execute the job.
