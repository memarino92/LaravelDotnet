# Terminal question editing

`ConsoleComponents` uses `ConsoleTerminalQuestionInput` when its input is the actual console keyboard. The editor writes echoed input, suggestions and cursor control through the factory's output. Redirected readers keep the stream protocol and do not run completion callbacks.

```csharp
var components = command.OutputComponents();
var fruit = await components.AskWithCompletionAsync("Fruit", new[] { "apple", "apricot" });
var values = await components.ChoiceAsync("Services", new[] { "cache", "queue" }, multiple: true);
var password = await components.SecretAsync("Password", fallback: false);
```

Completion follows the pinned Symfony helper: typing filters suggestions by prefix, Up/Down cycle available matches, and Tab or Enter accepts a displayed match. Parameterized CSI sequences, including bracketed-paste markers, are consumed without leaking their parameters into answers. Left/Right and other non-cycling CSI sequences are ignored by the completion protocol. Highlighted suffixes use the `hl` formatter style; cursor save/restore and line-clear sequences preserve the typed prefix. Unicode backspace movement uses display columns, following the upstream editor's behavior.

Commas identify separate values only for multiselect choices. Ordinary completion values containing commas remain whole. Associative component choices offer both keys and labels, including gapped numeric keys. Completion providers receive the reference's current input prefix; enumerable providers are cached on their first completion request rather than enumerated in noninteractive or plain stream paths.

For another terminal transport or deterministic key replay, supply a caller-owned raw key reader:

```csharp
using var keys = new StringReader("ap\t\n");
var components = new ConsoleComponents(output)
{
    QuestionInput = new ConsoleTerminalQuestionInput(keys, output)
};
var fruit = await components.AskWithCompletionAsync("Fruit", new[] { "apple", "apricot" });
// fruit == "apple"
```

The raw-reader constructor assumes the host already owns terminal mode and key translation. It does not configure an arbitrary terminal or dispose either stream. The keyboard constructor uses `Console.ReadKey(intercept: true)` and cancellable availability polling, without spawning reader processes, blocking background reader tasks or changing global terminal modes. Hidden reads suppress echo, support backspace and honor the fallback policy if the platform cannot provide keyboard input. Ordinary key reads support multiline input terminated by EOT/Ctrl+Z and consume complete CSI sequences.

`ConsoleQuestionReadOptions` carries multiline, hidden/fallback, completion, default-presence, multiselect and question-text context. `IConsoleComponentQuestionInput` retains its original overload; its default context overload forwards to existing implementations. Hosts that need this context can override the new overload. A `ConsoleQuestionAbortedException` signals EOF to the factory, which applies defaults, interactive-state changes and prior choice-validation errors. A defaulted completion at EOF returns the default and keeps interactive state, matching the terminal helper's distinct behavior.

Cancellation, callback failures and concurrent reads release the editor's guard. Hidden completion is rejected before input is read. No prompt, key reader or writer becomes owned by the factory/editor.

Deterministic fixtures execute the unchanged pinned `QuestionHelper::autocomplete` implementation, formatter and cursor with memory-backed key streams. The exporter reads key literals directly from ten original test methods and the original comma-valued and multibyte providers. Only native terminal-mode commands are substituted; every case verifies entry and restoration. Additional vectors compare ANSI output, callback prefixes, return values, exact abort messages and remaining keys. This validates editor protocol independently of a physical TTY. The full upstream question-helper suite's PTY, timeout and signal tests remain separate native-host work; these comparisons do not claim those tests have run.
