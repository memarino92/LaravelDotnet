# Console progress and sections

The [style-guide progress helpers](console-style-progress.md) add retained start/advance/finish operations, themed bar factories and lazy progress iteration on `OutputStyle`.

`ConsoleProgressBar` provides determinate and indeterminate progress over a caller-owned `TextWriter` or `OutputStyle`. It supports restart/resume, explicit or inferred maximums, progress estimates, redraw throttling, custom characters/messages/formats, multiline output and OSC 9;4 taskbar progress. Progress frames flush buffered writers. Disposing a bar removes its active registration and resets its taskbar state while leaving the writer open.

```csharp
using var bar = new ConsoleProgressBar(GetOutput(), records.Count);
bar.Start();
foreach (var record in records)
{
    Process(record);
    bar.Advance();
}
bar.Finish();
```

`Start(maximum, startAt)` resumes from a nonnegative position. `SetProgress`, `Advance`, `SetMaxSteps`, `Finish`, `Clear` and `Display` preserve the pinned restart and duplicate-frame behavior. Finishing does not append a newline; the caller controls subsequent layout. `BarWidth`, `BarCharacter`, `EmptyBarCharacter`, `ProgressCharacter`, `Overwrite`, `RedrawFrequency`, `MinSecondsBetweenRedraws` and `MaxSecondsBetweenRedraws` configure rendering.

`Iterate(values, maximum)` starts lazily, yields each original value, advances after it, then finishes. Countable collections infer their maximum unless an explicit maximum is supplied. A later uncountable iteration drops an earlier inferred maximum, while retaining a manually configured one. Read-only collections are counted without pre-enumeration. Empty iteration retains the native zero-maximum behavior.

Command helpers `WithProgressBar(totalSteps, callback)` and `WithProgressBar(values, callback)` run the pinned callback pattern. Integer callbacks run once and control their own advances. Collection callbacks receive `(value, bar, key)` before the automatic advance; dictionary keys retain their original type. Collection overloads return the original collection object. As upstream does, these command helpers require countable collections; use `Iterate` for an uncountable iterator. Helper-owned bars are disposed even if a callback throws.

The default format follows writer verbosity. `SetFormat` accepts a registered name or a placeholder template; `SetFormatDefinition` registers named templates. Built-in placeholders include `current`, `max`, `bar`, `percent`, `elapsed`, `remaining`, `estimated` and `memory`. `SetMessage` supplies additional named text. `SetPlaceholderFormatter` overrides a placeholder for one bar; the static definition API supplies global callbacks. Common string/integer/fixed-point printf padding is supported in placeholder suffixes such as `%percent:3s%`. Unknown placeholder names remain literal. Remaining/estimated placeholders require a configured maximum.

Constructor arguments allow an injected `TimeProvider`, terminal-width function and memory measurement. The default memory measurement uses CLR managed memory. Width detection reads `COLUMNS` with the pinned numeric-prefix behavior, then uses host console dimensions when the variable is absent. Widths are represented as .NET integers. Tests inject clocks and widths instead of sleeping or changing process-global settings.

`ConsoleSections` creates independently redrawable `ConsoleSectionOutput` styles sharing one underlying writer and formatter. A section retains `Content`, exposes its viewport as `VisibleContent`, supports `MaxHeight`, `Overwrite` and `Clear`, and accounts for terminal wrapping, tabs, graphemes and wide characters. Sibling sections are repainted when an earlier section changes. Literal markup is measured without formatting it a second time. Async writes retain the underlying asynchronous sink hooks and cancellation; section disposal leaves the stream open.

```csharp
var sections = new ConsoleSections(GetOutput(), terminalWidth: () => 100);
using var imports = sections.CreateSection();
using var exports = sections.CreateSection();
using var importBar = new ConsoleProgressBar(imports, 20);
using var exportBar = new ConsoleProgressBar(exports, 10);
importBar.Start();
exportBar.Start();
```

Decorated bars emit OSC taskbar updates. Multiple active determinate bars collapse to an indeterminate taskbar indicator; finishing one lets the remaining bar resume its percentage. `PauseAll` and `ResumeAll` are reentrant and must be balanced. Section taskbar writes bypass retained content and its line counts. Use `using` for bar lifetime management and synchronize concurrent writes to a shared terminal.

The original Symfony progress suite runs unchanged: 103 methods expand to 106 cases with 141 assertions. Its one explicit `expectNotToPerformAssertions` case is named in the pinned native manifest; all other cases require positive assertions. The original section suite passes 32 cases / 34 assertions, and Laravel's callback suite passes three cases / 24 assertions. Deterministic native fixtures cover 1,728 state/render programs, 1,536 section programs, 96 multi-bar section programs and terminal environment conversion. CLR regressions cover estimates, throttling, iteration, custom formats, collection counting, buffered output, callback cleanup, async hooks and external ownership. This slice does not implement tables or the remaining rich console controls.

For unknown amounts of work, see [indeterminate progress indicators](console-progress-indicator.md).
