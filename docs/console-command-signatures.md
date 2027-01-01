# Console command signature port status

The shared console layer is in progress. Its signature-parser baseline pins the production Laravel parser and Symfony argument/option models. The full native runner executes all seven original `ConsoleParserTest` methods unchanged: 7 tests and 79 assertions pass.

The `console-parser` fixture extracts all nineteen literal parser calls directly from the original test source and observes the full models returned by production code. Twenty additional vectors cover Unicode, ASCII versus Unicode whitespace, greedy defaults, comma splitting, modifier/equals trimming, shortcuts, malformed braces and option errors. Two exports match deterministically.

These observations preserve behaviors that a generic split/trim implementation would miss. For example, an empty argument default retains `argument=` as a required argument name, while an empty option default produces an optional-value option with a null default. A full-width Unicode space remains part of a command name. Whitespace inside a shortcut can remain significant. CLR replay must preserve those results rather than infer them from the original assertions alone.

The native runner now supports suite-specific bootstrap files; its original queue-work suite remains separate. CLR signature definitions/parser, replay, package verification and the full local merge gate are still required. Argument binding and the general console kernel are later parts of the same console-layer work.
