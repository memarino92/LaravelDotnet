# Slug generation

`Str.Slug(string? value, string separator = "-", string? language = "en", object? dictionary = null)` generates slugs using Laravel's conversion pipeline. `Stringable.Slug` returns a new facade through its subclass factory.

```csharp
Str.Slug("hello world"); // "hello-world"
Str.Of("user@host").Slug().Value(); // "user-at-host"
Str.Slug("ä ö ü", language: "de"); // "ae-oe-ue"
Str.Slug("سلام دنیا", language: null); // "سلام-دنیا"
Str.Slug("500$ bill", dictionary: new Dictionary<string, string> { ["$"] = "dollar" });
// "500-dollar-bill"
```

The pipeline applies [ASCII conversion](string-ascii.md) unless the language is null, empty or `"0"`. It normalizes underscores or dashes into the separator, applies dictionary entries sequentially, lowercases with the pinned Unicode rules, retains separator characters/letters/numbers/whitespace, collapses separator characters and whitespace, then trims separator bytes from both ends. An empty separator removes whitespace. Disabling ASCII conversion retains Unicode letters and numbers.

Null dictionary selects the default `@` → `at` mapping. Pass an empty iterable to disable it. Dictionaries use the existing array/collection entry conventions, with UTF-8 string keys; values support the framework's PHP-style scalar/array string conversion. Each replacement is wrapped in separators. Entries run in order, so later entries can replace text inserted by earlier ones. String and non-iterable dictionaries throw `ArgumentException`.

Separators follow the upstream regex replacement and trim rules. Dollar/backslash sequences can reference regex captures during normalization and collapse; they are not always literal replacement text. Multi-character separators form a character class for collapse and a byte character mask for final trimming. PHP-style `a..z` ranges apply during trimming. Malformed trim ranges continue with the partial mask, matching PHP's result; PHP warnings are recorded in fixtures and are not emitted as CLR warnings. The standalone trim APIs retain their existing exception behavior for malformed ranges.

`Str.SlugUtf8` accepts arbitrary input bytes, with overloads for string or byte-span separators. Fluent `Stringable.Slug(ReadOnlySpan<byte> separator, ...)` retains raw results. Unicode regex errors produce the upstream empty intermediate result. Because final trimming uses bytes, a multibyte separator can leave malformed UTF-8 at an edge. The byte APIs preserve it; string results use strict decoding and throw `DecoderFallbackException`. String arguments require valid UTF-16.

The `string-slug` fixture records 6,691 calls, including complete Laravel `testSlug` and `testAsciiNull` methods. The latter also checks the existing ASCII predicate/converter. Matrices cover default/disabled ASCII conversion, locales, empty and multi-character separators, replacement templates, dictionary order and weak conversions, every byte, malformed UTF-8, trim ranges and seeded input. The main `stringable` fixture replays the complete fluent `testSlug`. CLR checks cover default/empty dictionaries, raw results, strict text boundaries, immutability and subclass factories.

Regenerate observations with `./tools/fixtures.ps1 -Suite string-slug -Php <pinned-php>`; append `-Check` to verify deterministic output. The exporter requires PHP 8.4.29, validates the installed portable-ascii source hashes and records PHP diagnostics alongside results. The character-mask adaptation retains the [PHP notice](../LICENSE.php.md).
