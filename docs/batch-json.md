# Batch JSON

Serialize a `Batch` or `BatchFake` with `System.Text.Json` to obtain Laravel's batch metadata shape:

```csharp
string json = JsonSerializer.Serialize(batch);
```

The output uses `id`, `name`, `totalJobs`, `pendingJobs`, `processedJobs`, `progress`, `failedJobs`, `options`, `createdAt`, `cancelledAt` and `finishedAt`. Failed-job IDs, fake added/deleted state, runtime repositories and extra derived-type properties are omitted, following the native batch representation.

`Batch.JsonSerialize()` supplies the same JSON-ready projection for `IJsonSerializable` consumers. `ToArray` and `IArrayable` retain the raw CLR metadata representation, including timestamp objects and callback delegates; serialize the batch or its JSON projection for wire output.

## Options and timestamps

Empty PHP arrays encode as `[]`. Indexed lists remain arrays, associative arrays become objects, and explicit PHP object envelopes remain objects even when empty. Valid UTF-8 byte strings become JSON text. `IJsonSerializable` and `IArrayable` option values contribute their representations. CLR enum values follow the framework's integer/string backing convention.

Named callback references encode as their stable keys. Unnamed delegates encode as empty objects, corresponding to native closure metadata. Serialization does not invoke callbacks or expose captured target fields. A loaded batch can be serialized after its service scope closes because projection does not resolve repositories or handlers.

Dates are formatted in UTC with six fractional digits and a `Z` suffix, matching native Carbon JSON. Null terminal timestamps remain null.

Invalid UTF-8/Unicode strings or keys, nonfinite numbers, recursive values and runtime resources throw `JsonException`. Caller depth limits and formatting options are respected. JSON is an outbound view; deserialize application request DTOs and retrieve batches through their repository rather than deserializing `Batch`.

## Hosting and derived types

`Batch` and `BatchFake` carry converter attributes for standalone use. `AddLaravelBatches` also registers `BatchJsonConverter` with both minimal HTTP and MVC JSON options, once per options instance. This includes application-defined derived batch types and ignores their extra properties.

For standalone serialization of a user-derived concrete type, pass options containing `new BatchJsonConverter()`, apply the converter attribute to that type, or serialize through the declared `Batch` type. System.Text.Json does not automatically apply the base attribute to every derived concrete type.

## Native coverage

The `batch-json` fixture observes native `Batch::jsonSerialize` through throwing `json_encode` calls. Cases cover lists/maps, empty arrays/objects, callbacks, dates, fake state and invalid data. The exporter preserves JSON object-versus-array identity when recording results. CLR tests add named callback projection, captured-state omission, Unicode/depth errors and HTTP/MVC converter registration.

Regenerate/check with `./tools/fixtures.ps1 -Suite batch-json -Php <pinned-php> [-Check]`.
