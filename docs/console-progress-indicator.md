# Indeterminate progress indicators

`ConsoleProgressIndicator` renders progress when the final amount of work is unknown. The caller advances it; it starts no background task or timer and leaves the supplied writer open.

```csharp
var indicator = new ConsoleProgressIndicator(output);
indicator.Start("Discovering files...");
foreach (var file in DiscoverFiles())
{
    Process(file);
    indicator.Advance();
}
indicator.Finish("Discovery complete.");
```

The default animation cycles through `-`, `\`, `|`, `/` at a minimum interval of 100 milliseconds. An advance before the next deadline does nothing; an eligible advance moves exactly one frame. Constructor parameters customize the interval, frame strings and final marker. At least two frames are required. `Finish(message, finishedIndicator)` can replace the final marker, which remains in effect on subsequent starts.

`SetMessage` redraws an active indicator immediately and stays silent before starting or after finishing. Starting twice or advancing/finishing before starting throws the native state error. Finishing permits restarting and resets the animation and elapsed-time origin.

Decorated streams use carriage return plus ANSI line clearing. Plain streams print only starts, message changes and finishes, with an additional finishing newline. A `ConsoleSectionOutput` uses section overwrite and adds no extra finishing newline, so multiple indicators can coexist. The helper keeps the channel supplied to it: passing `ConsoleOutput` writes to stdout; pass `channels.ErrorOutput` to use stderr.

Formats are selected at construction from verbosity and decoration: `normal`, `verbose`, `very_verbose` and their `_no_ansi` variants. Verbose formats add elapsed time; very-verbose/debug verbosity also adds memory. An explicit format argument names one of those definitions. Unknown names, including `debug`, resolve to an empty format, matching the pinned helper. Quiet/silent output remains filtered. Placeholder formatter definitions are process-wide and can be queried or replaced with `GetPlaceholderFormatterDefinition` / `SetPlaceholderFormatterDefinition`; changes apply to existing indicators. Format suffixes such as `:6s` do not add padding in this native helper.

Hosts and tests can inject `TimeProvider` and a memory-usage callback. Fixtures substitute only the pinned PHP helper's clock and memory functions and compare frame output, errors, deadline boundaries, restart, persistent final markers, formats, verbosity and section protocols. The original Symfony `ProgressIndicatorTest` runs unchanged alongside deterministic CLR replay and multi-section checks.
