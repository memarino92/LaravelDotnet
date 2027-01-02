# Console application

`ConsoleApplication` is a scoped registry and execution host for Laravel-style commands. It supports aliases, discovery, string/typed/structured calls, missing-input hooks, buffered output, five help/list formats and Bash/Fish/Zsh completion. ASP.NET Core or another .NET host owns the service provider and invocation loop.

```csharp
using LaravelDotnet.ConsoleSupport;
using LaravelDotnet.ConsoleSupport.Attributes;
using Microsoft.Extensions.DependencyInjection;

using var services = new ServiceCollection().AddLaravelCommand<Greet>().BuildServiceProvider();
await using var scope = services.CreateAsyncScope();
var artisan = scope.ServiceProvider.GetRequiredService<ConsoleApplication>();
artisan.Resolve<Greet>();
await artisan.CallAsync("hello \"Taylor Otwell\"");
Console.Write(artisan.Output());

[Signature("greet {name=World}", Aliases = ["hello"])]
sealed class Greet : Command
{
    protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken)
    {
        Info("Hello " + Input().String("name"));
        return ValueTask.FromResult(0);
    }
}
```

`AddLaravelCommand<T>()` registers a transient command and the scoped runner/application/event dispatcher. `AddLaravelConsole()` registers the host services without adding commands. Constructing `ConsoleApplication` directly also accepts an optional event dispatcher and version; the default name is `Laravel Framework` and version is `1.0.0`. `ConsoleApplicationStarting` runs during construction. Builtin commands initialize lazily.

## Registration and lookup

- `Resolve<T>()` / `Resolve(Type)` register an attributed `Command` lazily and return null; other concrete command types resolve eagerly through DI or `ActivatorUtilities`.
- `Add(IConsoleCommand)` registers a supplied instance and its aliases. `Resolve(string)` resolves a keyed `IConsoleCommand` service.
- `Discover(IEnumerable<Type>)` accepts concrete, closed `Command` subclasses. `Discover(Assembly, namespacePrefix)` includes the exact namespace and descendants; class-name suffixes have no special meaning.
- `Get(name)` requires an exact registered name or alias. `Find(name)` also accepts unambiguous namespace-segment abbreviations and an ASCII case-insensitive fallback. Missing/ambiguous lookups expose ordered `Alternatives` on `CommandNotFoundException`; namespace failures derive from it.
- `All()` returns a detached name-to-command dictionary, including aliases and hidden commands. `Has(name)` checks exact registration and materializes a lazy command. Successful construction is cached; failed construction can be retried.

Configuration and registry mutation should be serialized within the application scope. The service provider owns registered commands; the application owns only instances it constructs automatically. Supplied instances retain their caller owner.

## Calling commands

| API | Input |
| --- | --- |
| `CallAsync("greet \"Taylor Otwell\"")` | A tokenized command line; no shell is executed |
| `CallTokensAsync("greet", ["Taylor Otwell"])` | Argument/option tokens after the selected command name |
| `CallValuesAsync("greet", values)` | Named arguments, numeric positional keys and prefixed option keys |
| `CallAsync<Greet>(values)` | The registered command selected by its CLR type |
| `CallAsync(command, values)` | The supplied object's registered command name |

Each returns the exit status. An optional writer/reader remains caller-owned. Without a writer, `Output()` fetches and clears the most recent buffer; a second fetch returns an empty string. A failed command lookup retains the previous buffer. The framework releases internal buffer capacity on fetch, replacement and disposal. The executed input's `command` argument is normalized to the canonical command name, including alias calls.

Within a command, protected named/class calls share streams and selected global input context; silent calls use a null writer. See [console commands](console-commands.md) and [input binding](console-input-binding.md). Implement `IPromptsForMissingInput` to enable the protected `PromptForMissingArgumentAsync` and `AfterPromptingForMissingArgumentsAsync` hooks. `--no-interaction` keeps missing required arguments as validation failures. Input readers and cancellation tokens make prompts deterministic and bounded.

Only one top-level invocation may run on an application at a time. Nested framework calls use its existing context. Cancel and await an active invocation before disposing the application. Disposal attempts every owned command in reverse order, preserving a single failure or aggregating multiple failures; startup-event failures clean commands constructed during startup. Async disposal prefers `IAsyncDisposable`; synchronous disposal bridges async-only instances on the thread pool. Repeated disposal does not repeat cleanup.

## Application directives

Calls selecting a registered command honor `--version` / `-V` and `--help` / `-h` before normal command binding. Version takes precedence over help and bypasses normal argument validation. Help selects the help handler with the original command as its target; it supports descriptor options even when the selected handler does not define them. The selected command still resolves first, so DI constructor failures propagate before either directive produces output.

Raw option presence follows the native input form: argv short-option prefixes and long `--option=value` forms are recognized, while structured parameters use exact keys and native positional comparisons. A `--` marker stops directive detection. Structured `--version`, `--help`, quiet and silent keys remain present even with false/null values; their supplied values still appear unchanged in bound input. Quiet/silent suppression is configured from raw presence before binding. Cancellation before invocation leaves lazy commands and prior output untouched, and token inputs are enumerated once.

```csharp
await artisan.CallAsync("hello --version"); // application name/version, status 0
await artisan.CallTokensAsync("greet", ["--help"]); // command help, status 0
```

The deterministic `console-dispatch` fixture records 58 real calls, three lazy-lookup sequences and four version-format cases. Tests compare status, output, handler runs, constructor attempts and input snapshots. PHP's PSR activation wrapper is retained in the reference data; the .NET adapter propagates the original activation exception and compares its root-cause message. Missing-name diagnostics stay exact. These directives apply to the call APIs; the standalone host/kernel entry point remains a further slice.

## Help and lists

The builtins `help` and `list` support `--format=txt`, `json`, `xml`, `md` and `rst`. `list` supports namespace selection/abbreviations, `--raw` and `--short`; JSON/XML lists include hidden commands, matching the native descriptors. Full text lists collapse descendants below registered parent commands. `help sample tree leaf` walks a spaced command path, including parent aliases; namespace-only nodes display visible subcommands. Place descriptor options before extra path segments when they must bind before the input parser hands those segments to the help handler.

Help ignores binding/validation errors like its pinned native counterpart, retaining the successfully parsed input and remaining path tokens. An unsupported descriptor leaves the pending native help target until a successful help call clears it; an explicit sequence regression covers this behavior. `TerminalWidth` controls abbreviated-command ambiguity diagnostics and defaults to 80. Buffered help output remains unwrapped.

`Invocation` selects the displayed launcher and completion executable (its last token). The completion templates target an executable apphost or wrapper. `Shell` defaults to the host `SHELL` environment variable and can be configured explicitly.

## Runtime command trees

Registered parent commands can dispatch spaced child paths: `tree branch leaf value` selects `tree:branch:leaf`. Ancestor handlers do not execute. Their own options bind at their level, application options flow to the leaf, and local options remain available through `CommandChain`. An explicit `--` keeps remaining tokens as the current node's own arguments. A node with its own arguments can accept a word that names no child; otherwise unknown segments return native command suggestions.

Parent/child aliases resolve to canonical commands. An alias with descendants retains its path when canonicalizing it would orphan those descendants. Implicit intermediate nodes are omitted from the chain; ending on an implicit namespace lists visible descendants and returns status 1, matching the native default command. Global help targets the resolved leaf, while version still takes precedence before tree binding. The call APIs continue requiring a registered initial command name.

`ConsoleApplication.CommandChain` is available during execution and cleared after success, failure or cancellation. Its `Commands`, `Inputs` and `Levels` are read-only snapshots of the resolved levels. Lookup by canonical name or CLR type searches from the leaf backwards; generic `GetCommand<T>()` and `GetInput<T>()` helpers support ancestor access:

```csharp
var chain = Application!.CommandChain!;
var rootOptions = chain.GetInput<RootCommand>();
var scope = rootOptions?.String("scope").ToString();
```

A flat invocation has one level. Nested Laravel-style class calls retain the outer chain and its identity; a later top-level call gets a new chain. The native fixture covers 80 string/structured cases across nodes with and without their own arguments, ancestor options, shared option names, inherited application flags, hidden children, aliases with descendants, implicit nodes and help/version handling. A real Laravel nested-call observation and CLR failure/cancellation/snapshot checks cover chain lifetime. Fresh-package verification exercises both string and structured trees and class-based ancestor input lookup.

## Output state and verbosity

`OutputStyle` wraps a `TextWriter` without owning it and can be passed to `Command.SetOutput`. It is itself a writer, so existing `Line`, `Info` and normal writer calls use its newline tracking and filtering. `Verbosity` accepts `Silent`, `Quiet`, `Normal`, `Verbose`, `VeryVerbose` and `Debug`; nested styles share the underlying threshold. `WriteMessage`, `WriteMessages`, `WriteLines` and the verbosity overload of `WriteLine` accept a minimum threshold. `NewLines(count)` emits blank lines; negative counts fail before changing state.

`NewLinesWritten` starts at one (the shell's initial newline), while `NewLineWritten` starts false. As in Laravel, WriteMessage updates tracking even when output is suppressed. WriteLine tracking compares the full options value to verbosity; the default Normal format flag updates state even at quiet verbosity, while an explicit higher verbosity retains the prior state. Nested styles consult their underlying style for the current count. `GetOutput()` exposes the original writer; disposing a style leaves it open. The writer's `NewLine` controls emitted separators and trailing newline character counts, including Windows CR/LF behavior. Normal output parses markup; raw adapters preserve structured descriptors and completion streams. Nested styles share their formatter and decoration setting.

The five original `OutputStyleTest` methods run unchanged against the pinned Laravel runtime (eight assertions). A deterministic fixture adds 1,152 native observations of string/iterable writes, nested styles, underlying writes, newline tracking and six verbosity levels. The fresh-package consumer verifies nested state and writer ownership.

Application calls configure the output threshold from the raw global flags before binding: `--silent` wins over quiet, quiet wins over verbose, and `-v` / `-vv` / `-vvv` select increasingly detailed output. Structured integer `--verbose` values 2 and 3 retain their native distinction from strings. `SHELL_VERBOSITY` supplies the default at invocation time; nullable `ConsoleApplication.ShellVerbosity` overrides it per application. Calls leave the process environment unchanged. An existing output style retains its level when neither flags nor a recognized shell default override it.

`Command.GetOutput()` returns its live output style. `Line` and `Info` accept an optional `ConsoleVerbosity` minimum. Quiet calls can emit messages explicitly marked `Quiet`; silent calls suppress all standard thresholds. Nested class/named calls share the parent style and its changes, without reconfiguring output from child input flags. Silent nested calls use an immutable silent style over `TextWriter.Null`. Asynchronous writes and flushes forward to the caller's asynchronous writer, including cancellation, so streaming completion logs retain their host behavior. A second fixture covers 608 native application cases and 20 actual nested Laravel calls.

## Completion

`completion bash`, `completion fish` and `completion zsh` emit the embedded pinned scripts. They call `_complete` with `--shell`, repeated `--input`, `--current` and `--api-version`. The handler completes command names/aliases, options/negations, builtin values, namespace trees and rebased leaf input. Shell framing, descriptions and filesystem hints follow the native protocol; API version 2 enables path/directory markers.

`CompletionInput` exposes cursor `Type`, `Name`, `Value`, `FirstArgument`, the original tokens and full typed `Input`. It tolerates unfinished/unknown options while normal binding stays strict. `CompletionSuggestions` preserves ordered values/options and descriptions, with `SuggestPaths()` / `SuggestDirectories()` hints. Arguments/options accept copied `suggestedValues` or a `completion` callback; commands may override `Complete`:

```csharp
new CommandOptionDefinition("mode", acceptsValue: true, suggestedValues: ["fast", "safe"]);
new CommandArgumentDefinition("path", completion: (input, suggestions) =>
    suggestions.SuggestDirectories().SuggestValue("storage", "Application storage"));
```

`completion --debug` streams the existing last ten lines of the completion log, follows appends/truncation and honors cancellation. It owns an asynchronous file reader and starts no tail process. The lifecycle regression awaits cancellation, reuses the application and opens the log exclusively to prove the reader released it.

## Reference and validation

The reference is Laravel 13.45.0 with pinned Symfony Console/String v8.2.3 and PHP 8.4.29. `tools/test-native-framework.ps1 -Suite console-application` executes all fourteen original application tests unchanged (49 assertions), including actual isolated-process kernel discovery and both original missing-input fixtures. PHP token inventory excludes embedded fake test declarations, comments and helper classes.

The deterministic `console-application` fixture contains registrations/global definitions, 784 tokenizer vectors, actual prompt/help/list calls, 202 native cursor observations, 246 `_complete` calls, help/find error cases and alias execution. The exporter records the pinned upstream empty-token warning as observation data with a narrowly scoped handler; vendor code and the unchanged PHPUnit suite remain untouched. The source suite and fixture regeneration both pass locally. The full local gate verifies the support, framework and console partitions from their TRX reports and prints the current test totals.

RST option descriptions use the actual Symfony String mappings, ICU 77.1 Any-Latin, normalization/mark removal and generated Windows PHP iconv fallback observations. `console-ascii-data` regenerates the embedded table using the pinned Windows PHP runtime; 1,033 observations cover all static mappings, mixed scripts, combining marks, emoji and Unicode samples. The original Laravel transliteration pipeline keeps its original rules. The package includes the Symfony and ICU notices.

The fresh-package verifier exercises public application calls, all five descriptors, Unicode assets, namespaces and real completion protocols. The full local locked-restore/Release/package gate must pass before rebase merge; automatic CI remains manual. Further console slices include the host/kernel entry point, IO/verbosity behavior, bootstrap/isolation and scheduling. The complete Laravel framework port remains active beyond this application layer.
