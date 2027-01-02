# Console tables

The [style-guide table helpers](console-style-tables.md) on `OutputStyle` provide themed tables, horizontal layouts, definition lists and section-aware `CreateTable` factories.

`Command.Table` renders headers and rows through the command's configured output:

```csharp
command.Table(new[] { "Name", "Role" },
    new[] { new[] { "Ada", "Developer" } }, "box");
```

For more control, construct `ConsoleTable` over a caller-owned `TextWriter` or `OutputStyle`. The renderer leaves the writer open and uses its formatter and newline.

```csharp
var table = new ConsoleTable(output)
    .SetStyle("box-double")
    .SetHeaders(new[] { "Name", "Description" })
    .SetRows(new object[] {
        new object[] { "Ada", "Builds tools" },
        new ConsoleTableSeparator(),
        new object[] { new ConsoleTableCell("Team", columnSpan: 2) }
    })
    .SetColumnMaxWidth(1, 24)
    .SetHeaderTitle("People");
table.Render();
```

`SetRows` replaces rows, `AddRows` and `AddRow` append, and `SetRow` replaces a numeric or named row. Headers can contain multiple rows. Cells accept scalar or string-convertible values, markup, explicit line breaks, row spans, column spans and [cell styles](console-table-styles.md). Ordinary array values inside a cell are rejected.

`Command.Table` also accepts `IArrayable` rows, including `Collection` and collections containing row collections. The helper converts the outer value once before enumerating rows; `Collection` exports its nested arrayable rows through its existing array conversion. Associative row and cell keys do not appear in the rendered table. Direct `ConsoleTable.SetRows` continues to accept row sequences.

Named styles are `default`, `box`, `box-double`, `markdown`, `compact`, `borderless` and `symfony-style-guide`. `SetStyle` also accepts a `ConsoleTableStyle`; `SetColumnStyle` selects a style for one column. Named style definitions retain shared identity, matching the reference registry. Clone a style before changing it when changes should stay local. The command helper accepts typed column-style dictionaries or named column-style dictionaries.

`SetColumnWidth` sets a minimum content width. `SetColumnWidths` replaces configured widths; `SetColumnMaxWidth` wraps content at a maximum width. Measurements use visible terminal columns, including wide characters and combining sequences. Formatting tags remain balanced across wrapped lines. Horizontal and vertical layouts are selected with `SetHorizontal` or `SetVertical`; titles use `SetHeaderTitle` and `SetFooterTitle`.

`AppendRow` requires a `ConsoleSectionOutput`. Decorated sections retain unchanged leading lines and redraw the changed suffix, including changes to column widths. Plain sections write the updated table in full. Repeated renders and section clearing are supported; output ownership remains with the caller.

The reference is Symfony Console 8.2.3 at `e118ac57813062a47ec6aa20e9a11c08f0aa850c`, used by Laravel 13.45.0. The unchanged native table suite has 72 methods, 255 cases and 261 assertions. One original case explicitly declares no assertions; the native harness permits that exact case while rejecting other assertion-free cases. The deterministic fixture executes the original rendering, layout, title, cell-style and grapheme providers, plus custom span/width/style and repeated section-update scenarios. `tools/fixtures.ps1 -Suite console-tables -Check` verifies regeneration against the pinned source hashes. `tools/test-native-framework.ps1 -Suite console-table` runs the original suite.
