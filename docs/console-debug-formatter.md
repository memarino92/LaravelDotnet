# Process-debug formatting

`ConsoleDebugFormatter` converts caller-supplied session events into console markup. It starts no process and writes to no stream. Applications feed their own command, request or background-work events and render the returned strings through existing output APIs.

```csharp
var debug = new ConsoleDebugFormatter();
output.Write(debug.Start("import", "Importing rows"));
output.Write(debug.Progress("import", "Read 100 rows"));
output.Write(debug.Progress("import", "Invalid row", error: true));
output.Write(debug.Stop("import", "Import failed", successful: false));
```

Each `Start` assigns a colored border, cycling through black, red, green, yellow, blue, magenta, cyan, white and default. Session IDs use case-sensitive string identity. Starting an existing ID resets its stream state and assigns the next color. Different sessions retain independent stdout/stderr state. The identifier constant is `ConsoleDebugFormatter.Name` (`"debug_formatter"`).

Consecutive chunks on one stream continue without repeating a prefix. Embedded LF adds the stream label to each subsequent line, including an empty trailing line. Switching between output and error inserts a separating LF and the new label. Empty chunks still begin that stream. Prefixes default to `RUN`, `OUT`, `ERR` and `RES` and can be customized, including empty strings.

`Stop` prepends LF when a stream has begun and renders a green success or red failure result. It preserves the native state distinction: success retains stream flags; failure clears them. Session borders remain available afterward. Call `Start` to begin a fresh run for that ID. Progress or stop before start throws an `InvalidOperationException` identifying the missing session. Keep the formatter scoped to the set of sessions it formats; state belongs to the instance.

Message and chunk contents remain markup. Call `ConsoleFormatter.Escape` for literal text, as the upstream process helper does before passing external process output to its formatter. Returned event separators use literal LF.

Fixtures replay the pinned debug formatter and compare raw markup plus decorated/plain rendering for stream transitions, continuation, empty/multiline chunks, custom labels, restart, stop-state differences, interleaved sessions and color wraparound. Symfony's original `ProcessHelperTest` also runs unchanged against the pinned PHP process runtime. This feature covers formatting; process execution remains a separate API concern.

Use the [console process helper](console-process-helper.md) to connect these diagnostics to an owned child process.
