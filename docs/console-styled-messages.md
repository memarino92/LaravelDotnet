# Styled console messages

`OutputStyle` provides the Symfony style-guide operations inherited by Laravel's output style. It shares its formatter, verbosity and bounded spacing history with ordinary writes and component questions.

```csharp
using var output = new OutputStyle(writer);
output.Title("Import users");
output.Section("Source");
output.Text(new[] { "Reading the input file", "Checking columns" });
output.Listing(new[] { "Name", "Email" });
output.Success("Import complete");
output.Warning("Some rows were skipped");
output.OutlineError("Could not open the next file");
```

`Block` accepts text or a sequence, an optional type label and formatter style, a prefix, decorated padding and escaping. `OutlineBlock` renders a bordered variant with optional label, border style, padding and escaping. Both preserve blank lines between separate messages, wrap by terminal columns and handle backslashes at line boundaries. Styled background padding uses ECH/CUF cursor sequences when decorated; undecorated or unstyled blocks retain spaces. Outline padding applies in both modes.

Convenience methods are `Comment`, `Success`, `Error`, `Warning`, `Note`, `Info` and `Caution`, with `OutlineSuccess`, `OutlineError`, `OutlineWarning`, `OutlineNote`, `OutlineInfo` and `OutlineCaution` for borders. Message methods accept a string or `IEnumerable<string>`. Null strings/elements are rejected before output, and input sequences remain unchanged.

`Title` and `Section` underline the longest visible line. `Text` adds the reference's one-space text prefix. `Listing` adds bullets and indents continuation lines while preserving already-indented items. Automatic blank lines follow the bounded history, including prior writes, empty writes, changed verbosity and questions. Laravel newline counters follow the underlying write operations even when output is suppressed.

Width is captured when the style is created, capped at 120 columns, with the Windows one-column adjustment. A reported zero width uses 120 before that adjustment. A host can supply `new OutputStyle(writer, terminalWidth: () => width)`; `windowsPlatform` can explicitly select the platform adjustment for deterministic rendering. The writer remains caller-owned, including after the style is disposed.

Use these methods for style-guide blocks and headings. [Console component messages](console-view-messages.md) supply Laravel's fixed view layouts. Question retries and long-secret warnings share the block renderer through the component factory.

The native harness runs all 34 original `SymfonyStyleTest` methods and their 72 cases unchanged, with all 62 source/fixture files pinned. Symfony Validator 8.2.3 is an exactly pinned reference-only dependency required by the original event-dispatcher test. Deterministic CLR comparisons cover each message operation, widths, labels, prefixes, styles, escapes, multiline and Unicode values, verbosity changes and mixed-operation sequences. Native tests for additional Symfony style operations do not imply those APIs are all ported to the CLR.

For markup strings without automatic output spacing, see the [message formatting helper](console-formatter-helper.md).
