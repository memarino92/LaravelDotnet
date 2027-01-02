# Console view messages

`ConsoleComponents` provides Laravel's labeled messages, alerts, bullet lists, two-column details and task component forwarding. These methods render the fixed framework view layouts directly over a caller-owned writer.

```csharp
var components = new ConsoleComponents(output, basePath: applicationPath);
components.Info("Connected to [database]");
components.Success("Import complete");
components.Warn("Using [fallback] configuration");
components.Error("Could not open [file]");
components.Alert("The application is in [production]");
components.BulletList(new[] { "Review changes", "Run tests" });
components.TwoColumnDetail("Status", "Ready!");
components.Task("Update [index]", () => ConsoleTaskResult.Success);
```

`Line(style, text)` accepts `info`, `success`, `warn` or `error`. Labeled messages highlight bracketed values, ensure final punctuation, remove a configured base-path prefix, and preserve the reference's padding, colors and blank lines. Alerts uppercase their content and center it across the available terminal width with colored padding. Lists use gray `⇂` markers and remove one trailing punctuation character. Two-column details preserve punctuation in the second value and use a flexible dot leader, capped by the view's 150-column parent width.

The layouts follow Termwind 2.4.1's element, width, inheritance and whitespace rules, including PHP's scalar Unicode width measurement. They use the existing formatter for normal, decorated and verbosity-filtered output. General-purpose HTML/CSS parsing is outside this API; user content is treated as text by the fixed views and can retain Symfony formatter markup, as in Laravel's escaped templates.

Passing `OutputStyle` enables newline-aware message spacing. Plain writers and the Symfony-style buffered/channel/section equivalents use the fixed leading margin. The optional `newLineAware` constructor argument lets a host explicitly select that contract. Hidden messages still perform their mutations and layout, and newline tracking follows the output methods used by the reference.

`BulletList` accepts dictionaries, sequences and Laravel `Collection`. Ordinary input arrays and sequences are left untouched. A `Collection` is mutated in place, in three passes, matching Laravel's component mutator behavior; its stored values become highlighted, punctuation-trimmed, relative-path strings. Dictionary keys are omitted from the rendered list.

Inside a command, `OutputComponents()` caches a factory for the current streams. Replacing output or input resets that cache. A registered `IHostEnvironment.ContentRootPath` supplies the initial base path and a registered `TimeProvider` supplies task timing. You can override `BasePath` explicitly. `TaskAsync` forwards typed asynchronous callbacks to the [task component](console-task-components.md). Stream and callback ownership remain with the caller.

The native reference suite passes all eleven original component methods with nineteen assertions. The message fixture records 644 factory invocations covering all seven message operations, labeled `Line` styles, ANSI output, Unicode, widths, scalar values, collection mutation, prior output and verbosity. Three CLR integration checks cover command factory lifetime, host roots and avoiding a terminal-sized temporary allocation for flexible leaders. Narrow-width PHP deprecations are recorded with an exact scoped handler; unrelated warnings fail fixture export. The nullable/typed CLR API does not emit PHP diagnostics. The Termwind MIT notice is pinned, included in the repository and checked inside the NuGet package.

The factory also provides [asynchronous component questions](console-component-questions.md). The existing command message helpers continue to use their established direct-output behavior.
