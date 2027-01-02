# Message formatting helper

`ConsoleFormatterHelper` builds strings containing console markup. It does not write to an output or add style-guide spacing. Render the result through an `OutputStyle` or `ConsoleFormatter`.

```csharp
output.WriteLine(ConsoleFormatterHelper.FormatSection("import", "Reading rows"));
output.WriteLine(ConsoleFormatterHelper.FormatBlock(new[] { "Import failed", "Invalid row" }, "error", large: true));
```

`FormatSection(section, message, style = "info")` returns a styled `[section]` prefix followed by the message. Section/message contents are preserved as markup. `FormatBlock(message, style, large)` accepts one string or an enumerable of strings. It escapes message markup, aligns the resulting lines using the pinned Unicode terminal-width rules and wraps each line in the requested style. Standard blocks add one space at each side; large blocks add two and include blank top/bottom lines. Returned lines use literal LF. Empty large blocks retain two empty styled lines. Enumerable messages are consumed once before alignment.

`Truncate(message, length, suffix = "...")` preserves the upstream boundary behavior: it returns the message unchanged only when `length - width(suffix)` is strictly greater than the message width. Otherwise it takes a prefix of up to `length` terminal columns and appends the suffix. The suffix is additional to that prefix width. Negative lengths use the underlying helper's suffix-relative substring semantics. Formatting tags remain part of the input string; this method does not strip markup before measuring or slicing it.

The helper identifier is available as `ConsoleFormatterHelper.Name` (`"formatter"`). Fixtures compare both returned markup and decorated/plain rendering across escaping, trailing backslashes, empty arrays, Unicode clusters, wide characters, multiline messages and truncation boundaries. All nine original Symfony `FormatterHelperTest` methods run unchanged.

For stateful session transcripts, see [process-debug formatting](console-debug-formatter.md).
