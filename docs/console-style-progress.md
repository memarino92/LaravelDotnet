# Style-guide progress helpers

`OutputStyle` provides Laravel's inherited style-guide progress operations over the existing `ConsoleProgressBar`:

```csharp
using var output = new OutputStyle(writer);
output.ProgressStart(3, " %current%/%max% [%bar%]");
output.ProgressAdvance();
output.ProgressAdvance(2);
output.ProgressFinish();
```

`ProgressStart` creates, starts and retains a bar. Starting again replaces the retained bar. `ProgressAdvance` and `ProgressFinish` require a started bar and otherwise throw `InvalidOperationException("The ProgressBar is not started.")`. Finishing completes the bar, writes two style newlines and releases the retained state. Disposing the style cleans up its retained bar while leaving the writer caller-owned.

`CreateProgressBar(maximum, format)` returns an independently owned bar without assigning that retained state. Callers can customize messages, formats, placeholders and redraw timing before starting it, then dispose it. The virtual factory is also used by retained progress and iteration, so hosts can customize those bars consistently. The style's optional terminal-width provider supplies progress rendering widths.

The style selects shaded `▓`/`░` characters on non-Windows hosts and in Hyper, with an empty progress cursor. Other Windows terminals keep the core ASCII characters. `UseShadedProgressCharacters` overrides that selection; null uses the platform/environment policy. Optional custom format strings are passed to the bar unchanged.

```csharp
foreach (var item in output.ProgressIterate(items, format: " %current%/%max% [%bar%]"))
{
    Process(item);
}
```

`ProgressIterate` creates its bar lazily when enumeration begins, preserves values and dictionary entries, and infers the maximum from countable inputs when no maximum is provided. Zero requests inference, matching the underlying helper. Advancing after a yielded item increments progress. Full enumeration finishes the bar and writes two style newlines. Breaking, disposing the enumerator or an input failure preserves partial progress and adds no finish/newline output. Registration is released without synthesizing extra terminal output. Iteration does not assign the retained `ProgressStart` bar.

Progress frames write through the underlying output rather than the style's message-spacing history. Console channels route frames to stderr; the style's finishing newlines remain on stdout. Core `ConsoleProgressBar` construction over `ConsoleOutput` follows the same stderr selection. `Command.WithProgressBar` uses the style factory, retaining its original collection/callback contracts and source formatting.

Fixtures execute the pinned style helpers with zero redraw intervals and fixed elapsed/memory placeholder callbacks. They compare manual control, independent bars, empty/countable/generator inputs, partial iteration, shading, all verbosity levels, decorated output, stderr routing, state, errors and newline tracking. The unchanged native Symfony style suite includes its original progress cases. CLR checks additionally verify keyed iteration, lazy creation, failure propagation, disposal and stream ownership.
