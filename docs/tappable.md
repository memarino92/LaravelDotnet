# Tappable

Import `LaravelDotnet.Support` to run a side effect without losing the original fluent value:

```csharp
var customer = new Customer().Tap(value => value.Name = "MyName");
var sameCustomer = customer.Tap().Apply(value => value.Save());
```

`Tap(Action<T>)` and `Tap(Func<T, TResult>)` execute once and return their original target, discarding any callback result. `Tap()` creates a `HigherOrderTapProxy<T>`; `Apply` accepts either an action or a function and always returns the original target. Exceptions propagate directly. Creating the proxy does not invoke anything or enumerate lazy collections. Null target values are passed to the callback; null callbacks throw `ArgumentNullException`.

Laravel's dynamic `tap()->method()` spelling becomes `Tap().Apply(value => value.Method())` in C#. Invokable objects are passed through their `Invoke` method group. Non-callable objects are rejected by the compiler. Existing instance `Collection.Tap` remains available; its callback receives the collection as before.

The reference fixture replays all four methods in Laravel's pinned `SupportTappableTest.php`. The non-callable PHP object case is represented by CLR callback validation; C# rejects that source expression before execution.
