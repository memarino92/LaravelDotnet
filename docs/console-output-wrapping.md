# Tagged console output wrapping

`ConsoleOutputWrapper.Wrap` follows Symfony Console's output-wrapper contract for terminal text. Width counts displayed columns, keeping grapheme clusters together and treating formatter tags as zero-width. It preserves markup in the result rather than applying styles or adding closing tags at every line boundary.

```csharp
ConsoleOutputWrapper.Wrap("日本語", 4); // "日本\n語"
ConsoleOutputWrapper.Wrap("one two", 3, lineBreak: "<br>"); // "one<br>two"
ConsoleOutputWrapper.Wrap("one two", 3, lineBreak: "$1"); // literal "one$1two"
ConsoleOutputWrapper.Wrap("https://example.com/", 5); // URL stays whole
ConsoleOutputWrapper.Wrap("https://example.com/", 5, allowCutUrls: true);
```

URLs stay whole by default, even when they exceed the requested width. `allowCutUrls: true` permits ordinary column-based splitting. Escaped tag delimiters remain attached to their backslashes and occupy one display column. Wide characters, emoji sequences, combining marks and existing CRLF breaks follow the pinned reference helper's behavior. A grapheme wider than the requested line occupies its own line intact.

`lineBreak` is literal text; replacement tokens such as `$1` are not interpreted. Existing line breaks are normalized to that separator, trailing LF breaks are removed, and spaces at wrapping boundaries follow the reference. Width zero returns text unchanged, including its original line endings. Negative widths and null string arguments are rejected.

The `ReadOnlySpan<byte>` overload decodes UTF-8 with replacement characters for malformed sequences before wrapping, including when width is zero. The string overload accepts ordinary CLR Unicode text. Both return strings and leave caller-owned buffers untouched.

Component question retry and warning blocks use the same wrapper. This helper is separate from `ConsoleFormatter`'s style-aware rendering and is suitable for preparing tagged output before writing it.

The native harness runs all fourteen original `OutputWrapperTest` methods unchanged (eighteen cases, sixty-nine assertions). Deterministic fixtures include its original data provider and native comparisons across URL policies, widths, custom separators, Unicode clusters, escaped tags, malformed bytes, private-use marker collisions and long tagged messages. Regenerate with `tools/fixtures.ps1 -Suite console-output-wrapping` and verify the original suite with `tools/test-native-framework.ps1 -Suite console-output-wrapping`, using the pinned PHP runtime.
