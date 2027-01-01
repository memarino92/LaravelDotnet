# Failed-job listing

`AddLaravelFailedJobs` registers a scoped `FailedJobListing` over the configured provider.

```csharp
var listing = scope.ServiceProvider.GetRequiredService<FailedJobListing>();
var entries = listing.Get(queue: "emails");
listing.Write(Console.Out, queue: "emails", json: true);
```

`Get` preserves provider order and returns ID, connection, queue, class name and failed timestamp. `Write` returns zero after writing JSON or plain text. Empty JSON is `[]`; empty text reports `No failed jobs found.` JSON uses Laravel's `id`, `connection`, `queue`, `class` and `failed_at` fields. Payloads and exception details are excluded. Text carries the same information without Laravel's terminal styling or dotted column layout.

Filtering follows the pinned command's PHP truthiness and loose equality: an empty queue or `"0"` does not filter; numeric strings such as `"01"` and `"1"` compare equal. Storage is read through `All`.

When a command exists, a nonempty string display name takes priority. Legacy PHP serialized commands fall back to their first quoted name, then the raw job handler. Missing/null commands use the handler directly. Malformed JSON yields an empty name. No command hydration, decryption or model lookup occurs. Recognized .NET durable command envelopes additionally use `data.commandName` when the display name is missing, so a legacy .NET row displays its type rather than the envelope's `format` key.

Cancellation is checked before reading storage and while projecting/writing rows. Provider and writer failures propagate. This is an application/CLI service, not an Artisan executable.

The `failed-job-listing` fixture executes all eight original Laravel listing tests and nine supplemental production observations. CLR tests replay structured projections, JSON output, original text assertions and provider access, and verify scoped registration, durable metadata and cancellation.
