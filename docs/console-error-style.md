# Error output styles

`OutputStyle.GetErrorStyle()` creates a fresh, non-owning style for diagnostic output. A style wrapping `ConsoleOutput` selects its current `ErrorOutput`. Without a console channel, it uses the current underlying output. Calling the method directly on the .NET `ConsoleOutput` convenience class also selects stderr.

```csharp
using var channels = new ConsoleOutput(Console.Out, Console.Error);
using var output = new OutputStyle(channels);
using var diagnostics = output.GetErrorStyle();
output.WriteLine("result");
diagnostics.Error("Unable to process the next item.");
```

Each call returns a new style with independent message-spacing history. The selected output retains its live formatter, decoration and verbosity; changing those through the returned style changes that output. A console's stdout settings remain independent of stderr. Replacing `ErrorOutput` affects subsequently created error styles; existing styles retain their selected writer. Disposing a style leaves caller-owned streams open.

Selection checks the immediate underlying output, matching Symfony's `getErrorOutput` behavior. A style wrapping another ordinary style keeps that style as its output rather than searching through it for console channels. Plain `TextWriter` hosts share the parent's live formatter and verbosity through a non-owning adapter.

The fixtures exercise the pinned Symfony `getErrorStyle` behavior through Laravel's output style, including the upstream channel-selection and ordinary-output fallback contracts. They compare raw writes, styled text/errors and tables, independent spacing, nested styles, all verbosity thresholds and live metadata changes. CLR checks cover replaced stderr channels and stream ownership. Interactive question input and event dispatch remain part of the existing command/question APIs.
