# Console task components

`ConsoleTaskComponent` renders a description, dot leader, optional runtime and final task status over a caller-owned writer. It uses the writer's formatter, newline and visibility threshold.

```csharp
var component = new ConsoleTaskComponent(output, basePath: applicationPath);
component.Render("Import [users].", () => ConsoleTaskResult.Success);
await component.RenderAsync("Update [index]", async cancellationToken => {
    await UpdateIndexAsync(cancellationToken);
    return ConsoleTaskResult.Success;
}, cancellationToken: cancellationToken);
```

`ConsoleTaskResult` values are `Success = 1`, `Failure = 2` and `Skipped = 3`. The corresponding labels are `DONE`, `FAIL` and `SKIPPED`. Integer 2/3 results select failure/skipped; other results, including boolean false, null, floating-point 2 and string `"2"`, select `DONE` under the reference's strict matching rule. Prefer the enum for application callbacks. Omitting a callback displays `DONE` without a runtime. Callbacks still execute when the output is hidden by verbosity.

Exceptions render `FAIL` before propagating. Async cancellation follows the same failure path after callback entry; cancellation before entry produces no output and does not invoke the callback. Final output after callback cancellation is written without the cancelled token so the failure label remains visible. Async rendering uses the writer's async hooks. Typed synchronous and `ValueTask<T>` callback delegates are supported; their values are passed through to the same result matching.

Descriptions highlight bracketed dynamic content, remove one trailing punctuation character and remove a configured base-path prefix wherever it appears. Dot leaders use the reference's code-point measurement and tag-removal expression, with the terminal width capped at 150. This intentionally differs from the table renderer's visible-column measurement. Supply a terminal-width delegate and `TimeProvider` for deterministic hosting or testing. Timing uses the provider's monotonic timestamps.

`FormatRunTime(TimeSpan)` exposes the default English formatting: durations up to and including one second use two-decimal milliseconds with comma grouping; longer durations use whole-second Carbon cascade units. The default cascade has seven-day weeks, four-week months and twelve-month years. Subclass and override `RunTimeForHumans` for a host-specific presentation or locale.

`ConsoleComponentMutators` exposes the four shared transformations:

- `EnsureDynamicContentIsHighlighted` returns text with bracketed content wrapped in bold markup.
- `EnsureNoPunctuation` removes one final `.`, `?`, `!` or `:`; it preserves the input scalar type when nothing changes.
- `EnsurePunctuation` adds `.` unless one of those four characters is already final; unchanged values retain their type.
- `EnsureRelativePaths` replaces the literal, case-sensitive `basePath + "/"` throughout the text. A null base path leaves the input unchanged; an empty base path removes forward slashes. It does not normalize Windows separators.

Inputs can be scalar or string-convertible .NET values. The reference fixture records the exact PHP deprecation for a null relative-path subject with a bound base path; that specific warning is retained as observation data, and other warnings still fail export. The nullable CLR API returns the converted empty string without emitting PHP diagnostics.

Validation uses hash-pinned Laravel 13.45.0 and Carbon 3.17.0. All eleven original component tests run unchanged with nineteen assertions. The CLR task/mutator tests cover 924 renderer cases, 64 mutator observations, nineteen timing boundaries and async cancellation/host hooks. The [message factory](console-view-messages.md) supplies the remaining fixed message layouts and task forwarding. Question adapters remain subsequent port work.
