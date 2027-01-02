# Console component questions

`ConsoleComponents` renders Laravel's styled `Ask`, `AskWithCompletion`, `Confirm`, `Choice` and `Secret` component prompts over caller-owned streams. Commands obtain the factory with `OutputComponents()`; its input, interactivity and default cancellation token come from the current command invocation.

```csharp
var components = new ConsoleComponents(output) { Input = reader };
var name = await components.AskAsync("Name", "Ada");
var description = await components.AskAsync("Description", multiline: true);
var proceed = await components.ConfirmAsync("Proceed?", defaultValue: false);
var selected = await components.ChoiceAsync("Environment", new[] { "local", "production" });
var password = await components.SecretAsync("Password", fallback: false);
```

Prompts preserve the reference punctuation, default labels, ANSI styles, two-column choice rows, retry error blocks and spacing after earlier output. Retry and warning blocks use the [tagged output wrapper](console-output-wrapping.md). Multiline stream input consumes through EOT (`\u0004`) or EOF and preserves embedded line breaks before trimming the result. Single-line input consumes through LF. The component does not print answers from readers, dispose input/output, or replace command prompt helpers.

`InputState.IsInteractive = false` returns defaults without reading or printing. Stream EOF disables further interactive questions; without a default it throws `ConsoleQuestionAbortedException("Aborted.")`, an `InvalidOperationException`. Terminal completion with a default returns that default while keeping interactive state; terminal completion without a default reports the question text in the abort exception. EOF after an invalid choice rethrows the previous validation error and keeps the interactive flag. Failed validation retries until success or the optional positive `attempts` limit is exhausted. Confirmation recognizes a leading `y` or `Y`; its default is false.

List choices return their original selected value. Dictionaries with string or gapped numeric keys return the selected key as a string, matching Laravel's associative choices. `multiple: true` accepts comma-separated input and returns an `object?[]` preserving order and duplicates. Duplicate string labels are ambiguous; callers can select by key. Choice defaults are validated even in noninteractive mode, except a null default, which returns null.

`AskWithCompletionAsync` accepts either `IEnumerable<string>` or `Func<string, IEnumerable<string>>`. Plain readers do not invoke completion callbacks, matching the reference's stream path. A host can supply `IConsoleComponentQuestionInput` through `QuestionInput` to implement terminal editing, completion and hidden-input policy. Its asynchronous method receives multiline/hidden/fallback flags, the completion provider and cancellation token, and returns the raw answer or null for EOF. The host owns echo and must honor the hidden-input policy. Hosts can override the context overload to receive `ConsoleQuestionReadOptions`, including the question text, default presence and multiselect flag; existing implementations of the original overload remain compatible. The built-in console keyboard now uses the [terminal question editor](console-terminal-questions.md), which implements completion, suggestion cycling and hidden responses through the configured output.

Each operation accepts a cancellation token. Cancellation and host failures propagate, release the question guard and resume paused progress bars. Concurrent questions on one factory are rejected before a second reader operation. Replacing a command's input or output resets its cached factory.

The fixture exporter executes the pinned Laravel components and Symfony question helpers with stty disabled and records prompt bytes, return values, exceptions, remaining input, interactive state, newline counts and completion calls. The unchanged eleven-method Laravel component suite remains independently executable with `tools/test-native-framework.ps1 -Suite console-view-components`. CLR tests additionally exercise host integration, cancellation, sequential/concurrent questions and command stream binding.
