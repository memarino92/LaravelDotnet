# Console input binding

`CommandInputBinder` binds Laravel signatures to tokens for an already selected command. Exclude the executable and command name; pass each shell-decoded argument separately. Binding also accepts an immutable `CommandSignatureDefinition` returned by `CommandSignatureParser`.

```csharp
var input = CommandInputBinder.Bind(
    "mail:send {users?*} {--Q|queue=default} {--tag=*first, second} {--force}",
    ["Taylor", "-Qbulk", "--tag=next", "--force"]);
var queue = input.String("queue").ToString(); // bulk
var users = input.Array("users");            // 0 => Taylor
var force = input.Boolean("force");          // true
```

The binder validates duplicate names, conflicting shortcuts, required-after-optional ordering and arguments after an array. It supports long options, short clusters, attached/separate values, repeated scalar options, replacement of array defaults, required and array arguments, and `--` to end option parsing. Long option names are exact. Value options do not consume a following token starting with `-`; use `--tries=-5` to supply a negative value. A bare optional-value option retains null, while `--option=` retains an empty string. An absent option uses its definition's default.

`CommandInputException.Error` distinguishes invalid definitions, invalid options and unexpected arguments. Messages preserve native diagnostics. Native short-option lookup uses byte keys; non-ASCII shortcut declarations do not make Unicode short tokens bindable. Error messages preserve the offending Unicode character.

`CommandInput` can also be constructed directly from argument and option dictionaries. Both inputs and returned snapshots are detached. `Arguments()` and `Options()` keep their separate values; `All()` performs a shallow root merge with arguments taking precedence over options. PHP numeric root keys are appended and renumbered by binding/default merges and by the combined view. CLR numeric-key dictionaries expose the same key/value graph as PHP sequential arrays.

The shared data contract includes dot-path presence and emptiness tests, conditional callbacks, scalar and strict conversions, identifiers, dates, intervals, enums, arrays, collections, `Only()` and `Except()`. `String()` and `Str()` return `Stringable`. `StringOrElse`, `IntegerOrElse`, `FloatOrElse` and `BooleanOrElse` provide lazy fallbacks. Conditional callbacks preserve the command-input owner when native behavior returns the receiver. `All(keys)` includes missing selected paths with null; `Only(keys)` omits missing paths. The read-only indexer supplies direct value access.

For an application-owned queue console entry point:

```csharp
var input = CommandInputBinder.Bind(QueueWorkCommand.Signature, tokens);
var options = QueueWorkCommandOptions.FromInput(input);
return await command.ExecuteAsync(options, Console.Out, stoppingToken);
```

`QueueWorkCommand.Signature` exposes the native argument/option defaults. `FromInput` preserves memory and backoff's supplied values, including null and empty strings. Numeric CLR options convert native null/empty values to zero. The worker's memory check uses native numeric casts, so null, empty and nonnumeric limits disable that limit; they do not restore the default. The general console kernel, command discovery and application-wide options remain later work.

The `console-input` fixture records 48 production Parser/InputDefinition/ArgvInput bindings, five direct containers and sixteen real WorkCommand bindings/worker-option constructions. Native worker observations use a fixed 100 MiB probe. Two exports match deterministically. Additional vectors cover definition equality, command-aware errors and Unicode shortcut diagnostics.

`console-input-contract` instruments the container factory used by all 28 original `CommandInputTest` methods, retaining real PHPUnit assertions. It records production reads, argument values, return types, errors, callback inputs/results/counts and owner identity. Stable observation IDs and a frozen clock make export deterministic. CLR tests replay every recorded interaction. Independently, `tools/test-native-framework.ps1 -Suite console-input` runs the original source unchanged: 28 tests and 419 assertions pass. This separates observation instrumentation from original-suite verification.

Fresh NuGet verification exercises public binding, selections, array replacement, callback ownership, diagnostics and worker mapping. The full local completion gate remains required before merge; automatic CI stays manual.

For structured named/typed values, use `CommandInputBinder.BindValues`. For scoped handlers and command calls, see [console commands](console-commands.md).
