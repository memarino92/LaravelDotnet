# Macros and mixins

`Rule`, `Str`, `Stringable`, `UriValue`, `Arr`, `Collection`, `LazyCollection` and cache `RateLimiter` support `Macro`, `HasMacro`, `Mixin` and `FlushMacros`. Each host owns its own registry. C# calls macros explicitly by name with `InvokeMacro`; URI, Stringable, collection and rate-limiter hosts also expose `InvokeMacroStatic`. Declared C# methods retain their normal behavior when a macro uses the same name.

```csharp
Rule.Macro("minimumName", (Func<int, StringValidationRule>)(minimum =>
    Rule.String().Min(minimum)));

var validator = new JsonValidator(new Dictionary<string, object[]>
{
    ["name"] = [Rule.Required(), Rule.InvokeMacro("minimumName", 3)!]
});
```

Registration replaces an existing name. Names are case-sensitive. Registering a null value makes `HasMacro` false and invocation reports a missing method. Unknown names throw `MissingMethodException`. `FlushMacros` clears that host's registry; an invocation already holding its callback can finish.

Typed CLR delegates receive positional arguments and follow CLR parameter types. Optional/default parameters and `params` tails are bound from the callback method. A delegate with one `object?[]` parameter receives the complete argument list. A delegate with one `object?` parameter receives one positional value. Invokable objects with a public `Invoke` method and static `MethodInfo` callbacks are also supported. Callback exceptions propagate without reflection wrappers. Invocation uses a separate argument array so callbacks cannot overwrite the caller's argument slots.

Use `MacroCallback` when a macro needs its receiver or host scope. C# closures keep their lexical captures; this explicit context replaces PHP closure rebinding:

```csharp
Collection.Macro("firstItems", (MacroCallback)((context, arguments) =>
    context.Target<Collection>().Take((int)arguments[0]!)));

var first = new Collection(new[] { "one", "two" }).InvokeMacro("firstItems", 1);
```

`MacroContext.Receiver` is null for static invocation. `HostType` is the runtime receiver type for instance calls, including derived collections. `Target<T>()` requires an appropriate instance. `context.InvokeMacro(...)` invokes another macro with the same receiver and registry. Collection subclasses share the base collection's registry; lazy and eager collection registries remain separate. Lazy macros need not enumerate their receiver unless their callback does.

`Mixin(object, replace: true)` invokes public and protected, non-special method factories and registers their returned callbacks by method name. Private methods and property accessors are excluded. With `replace: false`, existing names skip the factory itself, including any factory side effects. Factories may return typed delegates, `MacroCallback`, invokable objects or null. Exceptions propagate and previously imported methods remain registered. Construct mixins before importing them; constructors are not macro factories.

`MacroRegistry` provides the same behavior for other hosts. Create one registry in the host's shared state, supply its `Type`, and use `InvokeStatic` or `Invoke(receiver, ...)`. Receiver-aware callbacks can access members available to their C# code or call host-defined helpers; they do not acquire new CLR access privileges.

The `macroable` reference fixture executes all 16 pinned upstream test methods, retaining their assertions and observing trait operations. Four additional lifecycle scenarios cover both hosts and static/instance calls. The oracle checks the expected static-closure binding fallback diagnostic. [Laravel Macroable tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Support/SupportMacroableTest.php)
