# Markdown rendering

`Str.Markdown(string? value, object? options = null, IEnumerable<IMarkdownExtension>? extensions = null)` renders CommonMark with Laravel's GitHub-flavored tables, task lists, strikethrough, autolinks and HTML filtering. `Str.InlineMarkdown` omits the normal block parsers. Both return HTML strings. Fluent `Stringable.Markdown` and `InlineMarkdown` return new instances through the subclass factory.

```csharp
Str.Markdown("# Hello"); // "<h1>Hello</h1>\n"
Str.Of("**Hello**").InlineMarkdown().Value(); // "<strong>Hello</strong>\n"
var options = new Dictionary<string, object?>
{
    ["html_input"] = "strip",
    ["allow_unsafe_links"] = false,
    ["renderer"] = new Dictionary<string, object?> { ["soft_break"] = "<br>" },
};
Str.Markdown("<b>Hello</b>\nworld", options);
```

Options use the framework's array/dictionary entry conventions, including Collections and `IArrayable`. Nested dictionaries express configuration paths; a literal root key such as `renderer/soft_break` is ignored. Unknown options are ignored. Values use upstream types: booleans, strings, signed 64-bit integers, lists and dictionaries. Invalid values throw `ArgumentException` when the corresponding setting is accessed, matching the reference engine's lazy validation.

Supported settings include `html_input` (`allow`, `strip`, `escape`), `allow_unsafe_links`, `max_nesting_level`, `max_delimiters_per_line`, `renderer` separators, `commonmark` emphasis flags and unordered-list markers, `autolink` allowed/default protocols, `disallowed_raw_html.disallowed_tags`, and table alignment attributes, wrappers and `max_autocompleted_cells`. The delimiter budget applies to an inline block, including a multiline paragraph. The table-padding budget is shared across the document; explicit empty cells do not consume it. A nesting limit stops new block recognition while preserving paragraph continuation and inline syntax.

Raw HTML and unsafe link destinations are allowed by default, as in Laravel. For untrusted Markdown, select the HTML and unsafe-link policies appropriate to the application. The GFM disallowed-tag filter is not a general HTML sanitizer. Image data URLs allow the reference engine's PNG/GIF/JPEG/WebP exceptions when unsafe links are disabled.

Rendering uses pinned Markdig 1.8.0 with adaptations for League CommonMark 2.13.1 conventions. Extension objects implement Markdig's `IMarkdownExtension`; PHP extension classes are not CLR types. Extensions are registered in enumeration order after compatibility setup, can change the syntax tree or renderer registrations, and receive one pipeline setup and one renderer setup per call. Structural rendering honors replacement renderers, including table rows and cells. Inline rendering still registers the configured GFM inline extensions, matching Laravel's inline-only environment.

`MarkdownUtf8` and `InlineMarkdownUtf8` accept byte spans and return UTF-8 bytes. Markdown input must be valid UTF-8; malformed input throws `DecoderFallbackException`. String inputs must be valid UTF-16 and throw `EncoderFallbackException` otherwise. Null input renders an empty string. Newline and separator output follows the reference engine rather than trimming the HTML.

The `string-markdown` suite replays the complete original static `testMarkdown` and `testInlineMarkdown` methods, plus configuration, nesting and table-budget matrices. The main `stringable` suite replays both complete fluent methods, including extension registration observations. The `markdown-commonmark` suite records pinned Laravel results for all 652 CommonMark 0.31.2 examples in full and inline modes. CLR tests check typed/raw APIs, extension callbacks and replacements, iterator disposal, strict encoding, immutability and subclass factories.

Regenerate or verify with `./tools/fixtures.ps1 -Suite <name> -Php <pinned-php> [-Check]`. `markdown-url-patterns` separately generates the embedded URL patterns from the pinned reference parser. Exporters require PHP 8.4.29 and verify installed source/package pins. The framework retains [Markdig](../LICENSE.markdig.md) and [League CommonMark](../LICENSE.commonmark.md) notices. The specification fixture has its separate [CC BY-SA attribution and license](../LICENSE.commonmark-spec.md) and is excluded from the framework package.
