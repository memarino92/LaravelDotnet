# Style-guide table helpers

`OutputStyle` provides the table helpers inherited by Laravel from Symfony's style guide:

```csharp
using var output = new OutputStyle(writer);
output.Table(new[] { "Name", "Role" }, new[] { new[] { "Ada", "Developer" } });
output.HorizontalTable(new[] { "Name", "Role" }, new[] { new[] { "Ada", "Developer" } });
output.DefinitionList(
    "Application",
    new Dictionary<string, object?> { ["Environment"] = "local" },
    new ConsoleTableSeparator(),
    new Dictionary<string, object?> { ["Version"] = "1.0" });
```

`Table` and `HorizontalTable` render using a fresh clone of the `symfony-style-guide` definition with `<info>` headers, then write one style newline. `CreateTable()` returns that configured [ConsoleTable](console-tables.md) for further customization and rendering. It leaves the registered style unchanged and does not add the final newline itself.

```csharp
var table = output.CreateTable()
    .SetHeaders(new[] { "Name", "Description" })
    .SetRows(new[] { new[] { "Ada", "Builds tools" } })
    .SetColumnMaxWidth(1, 24);
table.Render();
```

Definition-list strings become two-column spanning titles. `ConsoleTableSeparator` inserts a separator. Dictionaries and array-like sequences contribute their first key/value entry; later entries in that row are ignored, preserving the native contract. Input collections retain their order and values. Empty entries render an empty label/value. Unsupported entries, null table collections and scalar strings used as table collections fail before output.

When the underlying writer is `ConsoleOutput`, tables use a fresh section so `AppendRow` can update them. Ordinary writers share the owning style's current formatter and verbosity, including changes made after creating the table. Section tables follow the section's captured verbosity and formatter object. Stream ownership remains with the caller.

Table rows write through the underlying output rather than the style's text-spacing history. The convenience helpers' final newline enters that history. Tables use their own cell widths and wrapping; the style message block's 120-column cap does not limit tables. `Command.Table` continues to expose its configurable named/custom table styles.

Deterministic fixtures execute the pinned Laravel `OutputStyle` helpers over stream and console outputs. They cover the original definition-list and ragged horizontal-table scenarios, spanning cells, Unicode/markup, empty entries, separators, creation-time state, formatter replacement, style cloning, prior text, following text and section appends. The unchanged native `console-styled-messages` suite independently includes all original style-table methods and fixtures.
