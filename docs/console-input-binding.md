# Console input binding port status

The native baseline is captured; CLR binding and the input container are in progress. The full native runner executes all 28 original `CommandInputTest` methods unchanged, with 419 assertions. The shared data-contract trait and enum fixtures retain their original directory layout and relative includes. The original queue-work and signature-parser suites also pass after this runner change.

The `console-input` fixture contains 38 production Parser/InputDefinition/ArgvInput bindings, five actual CommandInput container observations, and seven bindings using the real WorkCommand signature. It records errors, default versus explicitly supplied values, scalar/array replacement, short-option clusters, end-of-options handling, required arguments and invalid definitions. Two exports match deterministically.

The input container's production merge gives arguments precedence over options for colliding keys. Numeric PHP array shapes and reindexing are retained in observations. A present optional-value flag without a value is distinct from an absent flag: for example, bare `--memory` binds null, while an absent memory option binds its default. These results need to remain visible through CLR binding and worker-option integration.

The CLR implementation must cover the shared data-access contract, binding vectors, definition validation, error categories/messages, detached argument/option access and merge/selection behavior. Worker mapping must preserve nullable and empty option values. Public API documentation, fresh-package checks and the full local PR completion gate remain required before merge. The general console kernel and dispatch layer remain later work.
