# Console commands

`Command` combines Laravel-style metadata and typed input with scoped .NET constructor injection. Applications own command selection, the service scope and input/output streams. `CommandRunner` executes an already selected command.

```csharp
using LaravelDotnet.ConsoleSupport;
using LaravelDotnet.ConsoleSupport.Attributes;
using Microsoft.Extensions.DependencyInjection;

using var services = new ServiceCollection()
    .AddLaravelCommand<GreetCommand>()
    .BuildServiceProvider();
await using var scope = services.CreateAsyncScope();
var runner = scope.ServiceProvider.GetRequiredService<CommandRunner>();
return await runner.RunAsync<GreetCommand>(tokens, Console.Out, Console.In, stoppingToken);

[Signature("greet {user} {--loud}")]
sealed class GreetCommand : Command
{
    protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken)
    {
        var text = "Hello " + Argument("user");
        Info(Input().Boolean("loud") == true ? text.ToUpperInvariant() : text);
        return ValueTask.FromResult(0);
    }
}
```

`tokens` excludes the executable and selected command name. `AddLaravelCommand<T>()` registers a transient command and the scoped runner. `AddLaravelConsole()` registers the runner alone. Registered command factories and scoped dependencies are honored; unregistered concrete command types can be created through `ActivatorUtilities`. Registered instances remain owned by their service scope. The runner disposes only the unregistered instances it creates, preferring asynchronous disposal.

Override `HandleAsync` and inject dependencies through the command constructor. The handler's integer result is the exit status. Handler exceptions and cancellation propagate, and the invocation guard resets on every exit. Concurrent execution of the same command instance is rejected. Calls use the caller's scoped provider, streams and cancellation token:

```csharp
var status = await CallAsync<OtherCommand>(["Taylor"], cancellationToken);
var quietStatus = await CallSilentAsync<OtherCommand>(["Taylor"], cancellationToken);
var typedStatus = await CallValuesAsync<OtherCommand>(
    new Dictionary<string, object?> { ["user"] = "Taylor", ["--force"] = false },
    cancellationToken: cancellationToken);
```

`RunValuesAsync` and `CallValuesAsync` bind structured inputs without stringification. Named argument keys and prefixed option keys match Symfony ArrayInput behavior; numeric keys fill the next free argument slot, including array arguments. Explicit false flag values survive. A `--` key stops binding; a positional `--` value binds to nothing. Short-option keys name a complete shortcut rather than an argv cluster. Supplied array option values replace defaults directly. Both binding paths expose detached `CommandInput` values. `CommandInputBinder.BindValues` is also available independently.

`Input()` returns the shared typed container; `Input(key, fallback)` reads its combined view. `Argument`, `Option`, `HasArgument` and `HasOption` use their separate definition names, while `Arguments()` and `Options()` return native merged snapshots. This matters for numeric names: PHP renumbers numeric keys in snapshots, but individual argument/option lookup retains the original name. `SetInput`, `SetOutput` and `SetReader` replace the current objects. Readers and writers remain application-owned and are never disposed by command execution.

`SignatureAttribute` provides a signature and optional aliases. `AliasesAttribute` takes precedence over signature aliases. `HiddenAttribute`, `DescriptionAttribute`, `HelpAttribute` and repeatable `UsageAttribute` configure the corresponding read-only metadata. Attributes apply to the declared class, matching native reflection behavior. Protected `Signature`, `CommandName`, `CommandDescription`, `CommandHelp`, `CommandHidden` and `CommandAliases` properties provide class-based defaults. `SetHidden(false)` can make a hidden command visible. Metadata is initialized lazily after derived fields and constructors have run.

Without a signature, override `GetArguments()` and `GetOptions()` to return public `CommandArgumentDefinition` and `CommandOptionDefinition` objects. For example, `new CommandOptionDefinition("token", "t", valueRequired: true)` requires a value when the option is supplied; it does not make the option itself mandatory. Signature `--token=` remains an optional-value option. Public constructors validate invalid modes/defaults and normalize option names and shortcuts. Mixed and associative array defaults are retained, and returned defaults are detached snapshots.

`ChoiceAsync(question, choices, fallback, attempts, cancellationToken)` returns one string; `ChoicesAsync` returns an ordered list of strings. Both can return null when input is noninteractive and no default was supplied. Choices accept labels or canonical numeric indexes, including comma-separated multiple selections. Value matches take precedence over index matches, duplicates can be ambiguous, and PHP ASCII trimming rules apply. Invalid input retries until the attempt limit or input exhaustion; an exhausted stream can use a default, and after invalid input it retains the validation error. Prompts inherit the active invocation token when no explicit token is supplied. `Line` parses console markup and `Info` wraps its message in the info style. Tables and the remaining console IO helpers are later work.

The unchanged native suite passes all sixteen original `CommandTest` methods with 41 assertions. The deterministic `console-command` fixture captures thirteen actual base/named/anonymous command definitions (anonymous classes are extracted directly from the original source), six required-value argv bindings, twenty choice validators, twelve definition-constructor policies, eleven real pre-fed Command/OutputStyle questions, plain info output and twenty-two structured ArrayInput bindings with individual reads. Two exports match exactly. CLR counterparts cover every original method and all observations, plus scoped lifetime, disposal, stream ownership, cancellation and concurrent reuse.

Fresh NuGet verification exercises the public command/attribute APIs, typed input, required values, constructor injection, shared scoped dependencies, silent and structured nested calls, returned statuses and a real pre-fed choice. The full local completion gate remains required before rebase merge. Automatic CI remains manual. The [console application](console-application.md) supplies named command discovery, invocation, descriptors and completion. Host/kernel dispatch and isolation remain further slices.

`DidReceiveOptions()` is available to command subclasses when deciding how to prompt for missing input. It compares bound values strictly against their defaults, including application options during an application call. Explicitly supplying the default remains unchanged; a different type, array key/order or value counts as a change. The optional `CommandInput` parameter checks another bound input. The native reference runs both original `PromptsForMissingInputTest` methods unchanged, and a deterministic fixture covers 33 scalar/array observations. `Line(string)` and `Info(string)` retain their single-argument overloads for writer delegates alongside the verbosity overloads.

`CommandInput.IsInteractive` defaults to true and can be changed explicitly. Application calls configure it from raw `--no-interaction` / `-n` presence and negative quiet/silent shell levels, independently of the bound option value. A preconfigured quiet writer alone does not disable input. `InitializeAsync(cancellationToken)` runs after binding, before missing-argument prompts and required-argument validation. Its failures and cancellation release invocation guards and command-chain state.

Noninteractive `AskAsync`, `ChoiceAsync` and `ChoicesAsync` return their defaults without writing prompts or consuming the reader. Choice defaults still pass through the native validator; absent defaults return null, reflected in the nullable return types. Required missing arguments are validated instead of prompted. Successful missing-argument prompts update the existing input object, preserving live command-chain identity while previously fetched argument dictionaries remain snapshots. Nested calls create their own input: a truthy inherited `--no-interaction` disables it, while quiet output and silent-call writers alone do not. A false-valued raw no-interaction key can therefore disable a top-level call while its nested child remains interactive, matching Laravel.

The interactivity fixture observes 864 flat cases, 12 nested calls and 16 command-tree cases against the pinned Laravel runtime. It checks initialization state, required-argument closures, nullable defaults, validation errors, stream consumption and output suppression. Tree ancestors retain their native parser-input interactivity while the leaf receives the configured application state. The CLR regression covers initialization failure/cancellation, reuse and initialization-before-prompt order; package verification checks public input state, initialization and untouched noninteractive readers.

`SelectAsync` and `MultiSelectAsync` provide Laravel Prompts fallback selection. List overloads return selected strings. Dictionary overloads retain the CLR key type in `ConsoleSelection<TKey>` records with `Key`, `Label` and `SelectionIndex`. The latter records the answer position before optional None entries were removed, preserving the native associative-array positions without losing them when exposing an ordered .NET list. Use a named `fallback:` argument for a single dictionary default.

```csharp
var selected = await SelectAsync("Environment", new Dictionary<int, string>
{
    [1] = "Development", [2] = "Production",
}, fallback: 1);
Info(selected.Key.ToString());
var selectedFeatures = await MultiSelectAsync("Features", new[] { "mail", "queues" });
```

Options are copied before asynchronous reads. Labels take precedence over keys/indexes, duplicate labels report native ambiguity, comma-separated multiple selections retain order, and empty or invalid options/defaults follow native validation. Optional multiselect adds a None option; `required: true` omits it. An `IHostEnvironment` named Testing also omits the injected None, matching Laravel's testing fallback; subclasses can override `IsTestingPromptEnvironment`. Cancellation and bounded attempts are supported, and supplied readers/writers remain owned by the caller.

Unlike the primitive `ChoiceAsync` helper, Laravel Prompts select/multiselect require a non-null result. Disabled input therefore needs a usable default; native null-result/type failures surface as `InvalidOperationException` with the reference message. Initial EOF disables input. EOF after an invalid answer rethrows that validation error instead of retrying an exhausted reader indefinitely. Explicitly set `Input().IsInteractive = true` when reusing the same input for another interactive session. The runtime test reader rejects a second EOF read, bounding regressions without growing output forever.

The original `ConfiguresPromptsTest` runs unchanged: two methods expand to all 18 named provider cases. The fixture executes each original closure through its original real-command/real-stream helper, and adds 1,880 actual native calls covering keyed options, None filtering/positions, testing mode, defaults, EOF, interactivity and existing ask/choice helpers. CLR checks cover typed results, snapshots across asynchronous reads, reader/writer ownership and host environment integration. Prompt terminal decoration, richer validation callbacks and the remaining Laravel Prompts controls remain future slices.

`ConfirmAsync(question, fallback: false, cancellationToken)` uses Laravel's false default and the pinned confirmation normalizer: after PHP ASCII trimming, any answer beginning with ASCII y/Y is true, other nonempty answers are false, and empty input uses the supplied default. Disabled input returns that default without reading or printing a prompt. EOF returns the default and disables further interaction on the same input. The helper inherits the invocation token and leaves caller-owned streams open. The native fixture covers 92 default/answer/input-state cases and four repeated-confirmation sequences, including Unicode lookalikes, embedded NUL, EOF and remaining stream data. A CLR regression verifies cancellation cleanup and reuse; fresh-package checks exercise interactive and disabled confirmations.

`ConsoleFormatStyle` provides the ANSI style layer used by console formatting. It supports the pinned named/bright colors, RGB hex colors in `ConsoleColorMode.Ansi4`, `Ansi8` and `Ansi24`, ordered bold/underscore/blink/reverse/conceal options, and OSC 8 hyperlinks. `Apply(text)` returns the styled text without writing to a stream. Setters are fluent and atomic on invalid input; duplicate options do not duplicate escape codes. `Clone()` copies mutable style configuration.

```csharp
var style = new ConsoleFormatStyle("#f57255", options: ["bold"],
    colorMode: ConsoleColorMode.Ansi8, supportsHyperlinks: false);
Info(style.Apply("Processing"));
```

Omitting the mode detects COLORTERM before TERM, with a 4-bit default. Omitted hyperlink support is detected on first Apply and retained by that style, respecting JetBrains-JediTerm, older Konsole versions and IDEA_INITIAL_DIRECTORY. Explicit mode/capability arguments allow deterministic host configuration without changing process environment. The original ColorTest and OutputFormatterStyleTest execute unchanged against the pinned Symfony component (10 methods, 33 assertions); their direct .NET ports pass alongside 1,944 style cases, 2,307 hex-conversion cases and six mutation programs. The package consumer checks ten native environment scenarios, clones, invalid setters and RGB codes. The credited colormath algorithm retains its pinned MIT notice in the repository and NuGet package.

ConsoleFormatter parses named and inline markup, escaped tags, nested styles and hyperlinks. FormatAndWrap(text, width) wraps by terminal columns while preserving ANSI sequences and normalizing wrapped Unicode graphemes to NFC. Decorated controls ANSI emission; recognized tags are stripped when disabled. SetStyle/GetStyle support custom IConsoleFormatStyle implementations. Clone copies named styles independently; an active style stack retains its existing style references, matching upstream. ConsoleStyleStack also supports explicit push/pop/reset operations.

The unchanged native formatter suite passes 55 cases with 194 assertions, and the style stack passes five cases with eight assertions. The .NET formatter suite passes 4,592 tests including deterministic markup, Unicode, negative-width and stateful clone cases. Unicode width data is embedded with pinned Symfony and wcwidth notices. OutputStyle now applies the formatter at its underlying stream boundary, once across nested styles.


OutputStyle.Formatter and Decorated are shared through nested writers. ConsoleOutputOptions combines Normal, Raw or Plain with verbosity bits; Plain additionally strips unknown HTML tags after formatting, while Raw preserves the original message. WriteMessage/WriteLine and their iterable overloads accept these options, and WriteWithOptionsAsync retains host asynchronous writer hooks and cancellation. AsRawWriter() is a non-owning adapter for verbatim protocols and structured documents. Default TextWriter calls parse markup. The unchanged Symfony OutputTest passes 17 cases with 39 assertions; 16,896 native matrix cases cover option masks, suppression, nested writers and newline state.

Application --ansi takes precedence over --no-ansi when both are present; neither overrides a preconfigured writer unless supplied. Raw flag detection stops at -- and follows native presence rules for structured input. JSON/XML/Markdown/RST descriptors, rendered text descriptors, shell scripts, completion protocols and debug log forwarding use raw adapters.

Comment, Question, Error and Warn accept a message and an optional ConsoleVerbosity threshold through separate overloads. Line(message, style, minimum) wraps a named style; an empty style leaves the message unwrapped. Warn lazily registers the yellow warning style even for suppressed output, preserving a host-supplied warning style. Alert writes a comment-colored box with borders based on the Unicode code-point length after HTML tag stripping, then a blank comment line. NewLine(count) writes blank lines and returns the command. The deterministic fixture records 3,840 real calls to the pinned Laravel message helpers, including Unicode, markup, suppression and custom warning styles; it compares output and newline state without replacing the upstream implementation. Progress bars and callback helpers are documented in [console progress](console-progress.md); [table cell/style models](console-table-styles.md) are available and rendering remains ongoing work.

Commands can call protected SetVerbosity(ConsoleVerbosity) or SetVerbosity(string) to change their default message threshold without changing the output writer. The named levels are case-sensitive v, vv, vvv, quiet and normal; null or unknown names retain the configured default. Protected virtual ParseVerbosity allows a command to customize alias parsing. Info, Comment, Question, Error, Warn and Alert accept named-level overloads alongside enum thresholds, while single-message calls use the current command default. Line(message, style) also uses that default. The native fixture covers 1,248 parse/mutation programs, output filtering and writer-state independence.

ConsoleHelper exposes Length (graphemes), Width (terminal columns), Substring and SubstringToWidth, using the pinned console Unicode conventions. Wrapped/sliced Unicode is NFC normalized; CRLF is one grapheme. Byte-span overloads use strict UTF-8 first, then an explicitly supplied legacy Encoding, otherwise byte-level fallback. Legacy slicing counts encoded code points; encoding selection is local to the call. FormatTime(seconds, precision) formats elapsed progress values and FormatMemory(bytes) uses IEC units. RemoveDecoration(formatter, text) strips known markup, SGR sequences and OSC 8 links while restoring the decoration flag even on failure. The unchanged upstream HelperTest passes 60 cases / 61 assertions, and 766 CLR checks cover the original providers plus byte, Unicode, width, duration and state-restoration cases. These utilities are used by [progress bars and section output](console-progress.md).
