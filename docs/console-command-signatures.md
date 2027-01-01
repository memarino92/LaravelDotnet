# Console command signatures

`LaravelDotnet.ConsoleSupport.CommandSignatureParser` parses Laravel signature syntax into immutable command, argument and option definitions:

```csharp
var definition = CommandSignatureParser.Parse(
    "mail:send {users?* : Recipients} {--Q|queue=default} {--tag=*first, second} {--force}");
```

`Name`, `Arguments` and `Options` preserve declaration order. Argument definitions expose names, descriptions, required/array status and defaults. Option definitions also expose shortcuts and value modes. Flags default to false, optional scalar values default to null, and array defaults are read-only lists. Each parse owns independent snapshots. Missing command names and invalid option names throw `ArgumentException` with the native diagnostic; null CLR input throws `ArgumentNullException`.

The baseline pins the production Laravel parser and Symfony models. The full native runner executes all seven original `ConsoleParserTest` methods unchanged: 7 tests and 79 assertions pass.

The `console-parser` fixture extracts all nineteen literal parser calls directly from the original test source and observes the full models returned by production code. Twenty additional vectors cover Unicode, ASCII versus Unicode whitespace, greedy defaults, comma splitting, modifier/equals trimming, shortcuts, malformed braces and option errors. Two exports match deterministically.

These observations preserve behaviors that a generic split/trim implementation would miss. For example, an empty argument default retains `argument=` as a required argument name, while an empty option default produces an optional-value option with a null default. A full-width Unicode space remains part of a command name. Whitespace inside a shortcut can remain significant. CLR replay must preserve those results rather than infer them from the original assertions alone.

CLR replay compares every observed model field and error across the 39 native cases. Additional tests verify independent read-only snapshots and long/unclosed input. Matching uses nonbacktracking regular expressions with explicit native ASCII whitespace rules. All 42 parser tests and fresh NuGet verification pass; the consumer checks real public definitions, array/scalar/flag defaults, shortcuts, empty-default behavior and diagnostics.

The native runner supports suite-specific bootstrap files and verifies both the original queue-work and parser suites. The full local merge gate is required before merge. [Argument binding and the input container](console-input-binding.md) now build on these definitions. The general console kernel remains later work.
