# Fluent dumping

`Stringable.Dump(params object?[] arguments)` sends the string value, followed by each additional argument, to `VarDumper`. It returns the same receiver, including derived facades, so inspection can remain in a fluent chain.

```csharp
var values = new List<object?>();
var previous = VarDumper.SetHandler((value, label) =>
{
    values.Add(value);
    return null;
});
try
{
    var text = Str.Of("foo");
    text.Dump("one", "two").Upper();
    // values: "foo", "one", "two"; text still contains "foo".
}
finally { VarDumper.SetHandler(previous); }
```

`DumpHandler` receives `(object? value, string? label)` and returns an arbitrary object. A single-value call has a null label; multi-value fluent calls have labels `"1"`, `"2"`, and so on. Fluent dumping ignores callback return values. Direct `VarDumper.Dump(value, label)` returns the handler result. `SetHandler` returns the previous handler, and null clears it so the next dump selects the console renderer. Handler changes take effect on subsequent values in the same fluent call. Handler exceptions propagate and stop further dispatch.

Handler settings follow the current .NET execution flow: child tasks inherit the handler, and replacing it within a child does not overwrite the parent's setting. Restore the previous handler in `finally` when temporarily capturing values.

Valid UTF-8 string values reach the handler as CLR strings. Malformed UTF-8 reaches it as an independent `byte[]`, preserving every byte without exposing the receiver's storage. Additional arguments retain their original CLR types and object identities. Pass `(object?)null` for one additional null argument; passing a null argument array throws `ArgumentNullException` before dumping any value.

Without a custom handler, output goes to `Console.Out`. The CLR renderer uses indented `System.Text.Json` formatting, ignores reference cycles, includes fields, and supports named non-finite floating-point values. Binary arrays use JSON's Base64 representation. Unsupported JSON types fall back to `ToString()`. A label prefixes the output as `label: value`. This is a CLR diagnostic renderer; Symfony's PHP object casters, source-location HTML/terminal frontend and dump-server protocol are separate components that have not been ported. Applications can install a handler for a debugger, structured log or browser renderer.

`VarDumper.CreateConsoleHandler(TextWriter)` creates that renderer for an explicit writer without changing the installed handler or owning/disposal of the writer. The writer's newline setting is respected.

The `string-dumping` fixture records the complete original Laravel `testDump` and 25 additional scenarios through Symfony VarDumper 8.2.3. Cases cover empty/Unicode/raw input, multiple values, labels, nulls, booleans, numbers and arrays. The main `stringable` fixture also replays the complete original method. CLR checks cover handler replacement, callback failures, immutable raw snapshots, asynchronous isolation and console formatting.

Regenerate or verify with `./tools/fixtures.ps1 -Suite string-dumping -Php <pinned-php> [-Check]`. The exporter checks PHP 8.4.29, the installed Stringable source hash and the VarDumper package commit. See the [Symfony notice](../LICENSE.symfony.md).
