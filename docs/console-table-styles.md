# Console table cells and styles

`ConsoleTableCell` holds a string-convertible value, row/column span metadata and an optional `ConsoleTableCellStyle`. Numeric values use the pinned scalar string conversion. `ToString()` returns the cell value; style metadata is retained for table rendering. `ConsoleTableSeparator` marks a separator row and always has an empty value.

```csharp
var cellStyle = new ConsoleTableCellStyle(
    foreground: "yellow", alignment: ConsoleTableAlignment.Right);
var cell = new ConsoleTableCell(42, columnSpan: 2, style: cellStyle);
var separator = new ConsoleTableSeparator(columnSpan: 2);
```

Cell style options include foreground/background colors, text options, alignment and an optional cell format. `GetOptions()` returns a mutable snapshot, while `GetTagOptions()` selects non-null `fg`, `bg` and `options` values. Empty strings and `"0"` remain present. The original style object is retained by its cell. Alignment maps to padding as follows:

| Alignment | Padding |
| --- | --- |
| Left | Right |
| Center | Both |
| Right | Left |

`ConsoleTableCell.FromOptions` imports the pinned `rowspan`, `colspan` and `style` keys; `ConsoleTableSeparator.FromOptions` accepts the same options without a value. `ConsoleTableCellStyle.FromOptions` accepts `fg`, `bg`, `options`, `align` and `cellFormat`. Unknown keys and unsupported style objects produce the pinned validation messages. Spans and padding modes use .NET integer/enum types.

`ConsoleTableStyle` configures padding characters, horizontal/vertical borders, twelve crossing positions, header/row/content formats, title formats, border formatting and outside-border visibility. Its defaults match the pinned component. `SetHorizontalBorderCharacters` and `SetVerticalBorderCharacters` inherit the outside character when an inside character is omitted. Crossing defaults preserve the native distinctions between ordinary intersections and header-bottom intersections.

```csharp
var style = new ConsoleTableStyle()
    .SetHorizontalBorderCharacters("─")
    .SetVerticalBorderCharacters("│")
    .SetDefaultCrossingCharacter("┼");
style.CellHeaderFormat = "<info>%s</info>";
var copy = style.Clone();
copy.HeaderTitleFormat = "[%s]";
```

Border/crossing collections are snapshots. `Clone()` isolates subsequent style mutations. Empty padding is rejected without changing the prior value; `"0"` is valid padding. `ConsoleTablePadding` preserves the left/right/both numeric values used by the reference implementation.

The formatter accepts string-convertible cells and collection objects with an overridden `ToString`; ordinary arrays and objects without string conversion remain invalid. This follows the upstream string/Stringable contract while retaining .NET scalar formatting.

The original cell-style and table-style suites pass four unchanged methods / eight assertions. The deterministic fixture executes 13 cell-style constructions, 110 cell/separator cases and a style mutation/clone program against the pinned sources. All 124 CLR model checks pass alongside the existing formatter suite. Rendering, row/span placement, column width calculations and the command table helper remain the next table work.
