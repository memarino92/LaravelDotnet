# Conditionable

Import `LaravelDotnet.Support` to use conditional fluent operations with any reference type:

```csharp
var rows = new Collection(new[] { "one" });
rows.When(value => value.Count > 0, (value, condition) =>
{
    value.Put("status", "ready");
    return value;
});
```

`When` runs the callback for a truthy condition. `Unless` runs it for a falsy condition. An optional third callback handles the opposite branch. Callbacks receive the original target and resolved condition. A condition delegate receives the target and runs exactly once before selection. The implementation uses Laravel truthiness, including falsy `null`, `false`, zero, empty strings, `"0"` and empty arrays.

`When` and `Unless` preserve the target type; a null callback result falls back to the original target. Use `WhenResult` or `UnlessResult` when a callback can return another type. Those methods also fall back only for null, preserving results such as `false`, zero and empty strings. Missing fallback callbacks return the original target. Targets and primary callback delegates must be non-null; callback exceptions propagate directly.

## Higher-order operations

```csharp
rows.When(true).Apply(value => value.Put("status", "ready"));
rows.Unless().Capture(value => value.Count == 0)
    .Apply(value => value.Put("status", "nonempty"));
var result = rows.When(true).Select(value => value.Count);
```

`When(condition)` and `Unless(condition)` create a configured `HigherOrderWhenProxy<T>`. Without a condition, call `Capture` with a property or method selector before applying an operation. `Unless()` negates the captured condition. `Condition(value)` explicitly sets or replaces a condition without capture negation.

`Apply(Action<T>)` runs the selected side effect and returns the target. `Select(Func<T, object?>)` preserves the selected operation's result, including null, and returns the target when skipped. Skipped operations are never invoked. Capture occurs once; attempting another capture or applying an unconfigured proxy throws `InvalidOperationException`. These explicit selectors replace PHP's dynamic property and method interception.

The deterministic reference fixture replays all six original methods in Laravel's pinned `SupportConditionableTest.php` and 400 callback combinations covering condition resolution, fallback selection, null fallback and falsy return values. Collections share this evaluation logic. Lazy collection targets remain deferred unless the selected callback or condition enumerates them.
