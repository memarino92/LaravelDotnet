# LaravelDotnet

A community port of Laravel to .NET 10. Laravel PHP supplies the reference behavior. ASP.NET Core supplies hosting, endpoint dispatch, and handler injection. Laravel Rust takes a similar approach with Axum and Tokio. [Laravel Rust announcement](https://laravel.com/blog/introducing-laravel-for-rust)

## Try a route

Install the .NET SDK pinned in [global.json](global.json) (currently 10.0.102). From a directory where you keep projects, clone the port and create an ASP.NET Core app alongside it.

```sh
git clone https://github.com/memarino92/LaravelDotnet.git
cd LaravelDotnet
dotnet new web --framework net10.0 --output ../LaravelDemo
dotnet add ../LaravelDemo/LaravelDemo.csproj reference src/LaravelDotnet/LaravelDotnet.csproj
```

Replace `../LaravelDemo/Program.cs` with the following code.

```csharp
using LaravelDotnet.Routing;

var app = WebApplication.CreateBuilder(args).Build();
app.MapLaravelGet("/posts/{post:slug}", (string post) => $"Post slug = {post}")
    .WithName("posts.show");
app.MapLaravelGet("/latest", (HttpContext context) =>
    Results.LocalRedirect(context.RouteUrl("posts.show", new { post = "first-post" }, absolute: false)));
app.Run();
```

From the repository root, start the app.

```sh
dotnet run --project ../LaravelDemo --no-launch-profile -- --urls http://127.0.0.1:5080
```

Open [the example route](http://127.0.0.1:5080/posts/first-post) to see `Post slug = first-post`. The handler receives the path value. The endpoint's `RouteUri.BindingFields` metadata records `post → slug` for model lookup. Optional parameters use `{post:slug?}` with a nullable handler parameter. GET endpoints also accept HEAD.

Open [the redirect](http://127.0.0.1:5080/latest) to follow a generated URL to that same post. Give a route a name with `WithName`, then call `HttpContext.RouteUrl` with named values. It defaults to an absolute URL using the request's scheme, host, and path base. Pass `absolute: false` for a root-relative path. Extra named values become query parameters. A missing required value raises an exception identifying the route and parameters.

Pass a scalar for a single route parameter or a collection of positional values in template order. Use `named` to supply named values alongside the collection. For a route named `posts.comment` with template `/posts/{post}/comments/{comment?}`, the following call returns `/posts/42/comments/7?page=2&preview`.

```csharp
context.RouteUrl("posts.comment", [42, 7, "preview"], absolute: false, named: new { page = 2 });
```

In middleware or a handler, call `context.SetRouteUrlDefaults(new { tenant = "acme" })` to supply a default for `{tenant}` throughout the current request. Explicit values take precedence. For a binding field such as `{tenant:slug}`, use a dictionary with the key `"tenant:slug"`. Defaults apply only to parameters declared on the destination route.

Use `MapLaravelPost`, `MapLaravelPut`, `MapLaravelPatch`, `MapLaravelDelete`, `MapLaravelOptions`, or `MapLaravelQuery` for a specific HTTP method. Use `app.MapLaravelMatch("/webhook", ["GET", "POST"], handler)` to share a handler across methods. Including GET also enables HEAD. `MapLaravelAny` accepts the eight verbs in Laravel's router, including QUERY.

Use `app.MapLaravelFallback(() => Results.Text("Page missing", statusCode: 404))` to handle unmatched GET and HEAD requests. Applying it to `app.MapGroup("/prefix")` scopes the fallback to that prefix. Ordinary routes, including catch-all routes, take precedence regardless of registration order. [Laravel fallback tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Routing/FallbackRouteTest.php)

Register `app.MapLaravelRedirect("users/{user}", "/members/{user}")` for a 302 redirect. Use `MapLaravelPermanentRedirect` for 301 or pass an explicit redirect status. Destination path parameters use matching source names, including optional parameters. Relative destinations produce relative Location headers. CI imports every row of the [Laravel redirect route provider](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Routing/RouteRedirectTest.php).

Constrain a route or group with `WhereNumber("id")`, `WhereAlpha`, `WhereAlphaNumeric`, `WhereUuid`, or `WhereUlid`. Use `WhereIn("format", "json", "csv")` for alternatives or `Where("code", "[A-Z]{2}")` for a .NET regular expression. Matching covers the whole parameter, and a rejected value can match another endpoint. [Laravel route registration tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Routing/RouteRegistrarTest.php)

For a group of named routes, `app.MapGroup("/api").WithNamePrefix("api.")` turns a child named `users` into `api.users`. Prefixes compose across nested groups. Include the separator in the prefix. Use `AppendName` to build a route name in pieces and `context.CurrentRouteName()` to read the selected endpoint's name.

Use `context.RouteIs("admin.*", "dashboard")` to match the current route name. The same wildcard matching is available through `LaravelDotnet.Support.Str.Is(pattern, value)` and `Str.IsAny(patterns, value)`. An asterisk matches any number of characters. Pass `ignoreCase: true` when using the string helpers for case-insensitive matching. [Laravel string tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Support/SupportStrTest.php)

Import `LaravelDotnet.Http` for request path helpers. `request.LaravelPath()` strips surrounding slashes, returning `/` for the root. `DecodedPath()` decodes the application-relative path once, `Segment(1)` reads its first nonempty segment, and `PathIs("posts/*", "/")` tests wildcard patterns. Query strings and the application's mount path are excluded. [Laravel request tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Http/HttpRequestTest.php)

`request.LaravelUrl()` returns the absolute URL without the query. Use `FullUrl()` for its normalized query, `FullUrlIs(patterns)` for matching, and `FullUrlWithQuery` or `FullUrlWithoutQuery` to generate a modified URL. `Arr.Query` encodes dictionary and list values using bracket notation and RFC 3986 escaping.

Use `request.IsJson()` to check the incoming content type. For response negotiation, `request.Prefers("html", "json")` returns the best offered format, `Accepts` tests media types and wildcards, and `ExpectsJson` also accounts for AJAX and PJAX. CI imports Laravel's content preference data provider directly.

## Resolve a model from a route

Register an `IRouteModelResolver<Post>` in dependency injection and declare a `RouteModel<Post>` handler parameter. The resolver receives the URL value, the optional binding field, and the request cancellation token. Return a model on success or null when the record is missing.

```csharp
builder.Services.AddScoped<IRouteModelResolver<Post>, PostResolver>();
// After building the app
app.MapLaravelGet("/posts/{post:slug}", (RouteModel<Post> post) => post.Value);
```

A missing model returns HTTP 404 before the handler runs. Set a route-specific response with `.WhenModelMissing(context => Results.Redirect("/posts"))`. For an optional segment, a nullable wrapper lets the handler distinguish an omitted segment from a lookup that failed.

## Pipelines

Use `LaravelDotnet.Pipeline.Pipeline.Send(value)` to pass a value through synchronous middleware. `Through` replaces the stages and `Pipe` appends them. Each stage can change the input to the next stage, wrap its result, or return early. `ThenReturn()` uses the final input as the result. `Finally` receives the original input after success, a short circuit, or an exception. To resolve a registered `IPipe<T>` from DI when its turn arrives, pass the provider to `Send` and call `Pipe<TStage>()`. [Laravel pipeline tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Pipeline/PipelineTest.php)

## Events

Use `LaravelDotnet.Events.EventDispatcher` to register an action or a result-returning listener with `Listen`. `Dispatch("user.created", user)` runs exact listeners first, then matching wildcard listeners. Each receives the event name and ordered payload. Returning false stops propagation. `Until` returns the first non-null result. `Push` records a payload for later delivery through `Flush`, and `ForgetPushed` clears buffered registrations. [Laravel dispatcher tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Events/EventsDispatcherTest.php)

For object events, register `Listen<OrderPlaced>(listener)` or listen for an implemented interface. `DispatchEvent(orderPlaced)` passes the same instance to each listener. Concrete listeners run before wildcard listeners and then interface listeners. A wildcard sees the full CLR type name. `UntilEvent` and `Forget<TEvent>` support the same typed registrations.

Wrap a unit of work in `events.Defer(action)` or `await events.DeferAsync(callback)` to deliver events after the callback succeeds. Supply an optional list of exact event names to defer only those events. Each nested scope delivers its own events when it succeeds. Failed scopes discard their pending deliveries.

Register `services.AddLaravelEvents(events => events.Listen<OrderPlaced, OrderListener>())` and add `OrderListener` to dependency injection. The dispatcher is scoped. It resolves each registered `IEventListener<TEvent>` when its turn arrives, honoring the listener's service lifetime. Group registrations in an `IEventSubscriber` and call `events.Subscribe(subscriber)` or `events.Subscribe<RegisteredSubscriber>()`. [Laravel subscriber tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Events/EventsSubscriberTest.php)

## Configuration

`LaravelDotnet.Support.Arr` provides dotted lookups for dictionaries and lists. `Get` prefers literal keys, `Exists` checks a single key without traversal, and `Has` and `HasAny` distinguish missing entries from stored nulls. Use `GetOrElse` for a lazily evaluated default. `Arr.Dot` flattens nested lists and maps with an optional prefix and depth limit. `Arr.Undot` rebuilds a nested structure from dotted keys. `Only` selects literal root keys, while `Except` returns a copy with selected paths removed. `Forget` and `Pull` update a mutable dictionary and preserve sparse numeric keys. [Laravel array helper tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Support/SupportArrTest.php)

`LaravelDotnet.Configuration.ConfigRepository` accepts a dictionary of configuration values. Nested dictionaries and lists support dot notation. Literal top-level keys take precedence, so a stored key named `"app.name"` wins over the nested path. `Has` distinguishes a present null from a missing key. Use `GetValue<T>` for strict type checking, `GetMany` for multiple keys, and `All` for a snapshot.

```csharp
var config = new ConfigRepository(new Dictionary<string, object?>
{
    ["app"] = new Dictionary<string, object?> { ["debug"] = false }
});
bool debug = config.GetValue<bool>("app.debug");
```

Write a dotted path with `config["app.debug"] = true` or update several paths together with `SetMany`. `Push` and `Prepend` create a list when its key is missing. `Unset` assigns null and preserves the key, matching Laravel's configuration repository.

[Laravel configuration tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Config/RepositoryTest.php)

## Cache

`LaravelDotnet.Cache.ArrayCacheStore` stores values by reference within one process. Share an instance across requests to share its entries. Pass a `TimeSpan` to `Put` or `Touch`, or use `Forever` for a value without a deadline. Keys are literal strings, including dots. `Many` includes a null for every missing key. `Increment` and `Decrement` update counters atomically and retain a live entry's expiration. Pass a `TimeProvider` to control time in tests. [Laravel array cache tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Cache/CacheArrayStoreTest.php)

Call `store.Lock("invoice:42", TimeSpan.FromSeconds(30))` to create a lock handle and `Acquire()` to try taking it. A zero duration holds the lock until release. A second handle can call `store.RestoreLock(name, ownerToken)` to refresh or release work on behalf of the original owner. The token applies to the same store instance. Cache entries and locks have independent lifetimes and flush operations.

Use `handle.TryRun(action)` to run work immediately if the lease is available. Use `await handle.BlockAsync(wait, async token => ...)` to wait for a lease, run the callback, and release it even if the callback throws. The overload without a callback transfers responsibility for release to the caller. Contention beyond the wait raises `TimeoutException`. Waiting supports cancellation.

Wrap the store in `new CacheRepository(store)` for Laravel's application-level cache behavior. With `Put`, omitting the lifetime stores the value indefinitely and passing zero removes it. `Add` writes a missing key, `Pull` reads and removes it, and `Remember("menu", lifetime, LoadMenu)` computes the value on a miss. `RememberWithWarmth` also reports whether the value was already cached. A cached null counts as a miss. [Laravel cache repository tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Cache/CacheRepositoryTest.php)

Use `new RateLimiter(cache)` to track attempts across callers sharing the same store. `Hit(key, decaySeconds)` starts a fixed window on the first hit. `TooManyAttempts`, `Remaining`, and `AvailableIn` report its state. `Attempt(key, maxAttempts, callback)` checks the budget before running the callback and counts the attempt when the callback returns. CI regenerates the key translation table with Laravel's PHP implementation. [Laravel rate limiter tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Cache/CacheRateLimiterTest.php)

Attach one or more limits to an HTTP endpoint with `WithLaravelThrottle`. Share the limiter instance among endpoints that use the same budget. By default the budget is per authenticated name-identifier claim or remote IP address. Supply a partition function to key it by tenant or another application value.

```csharp
app.MapLaravelGet("/download", Download).WithLaravelThrottle(limiter,
    new HttpRateLimit("downloads", 3, 1), new HttpRateLimit("downloads", 50, 60));
```

Accepted responses include `X-RateLimit-Limit` and `X-RateLimit-Remaining`. When any window is full, the endpoint returns HTTP 429 with `Retry-After` in seconds and `X-RateLimit-Reset` as a Unix timestamp. The handler only runs for admitted requests. [Laravel throttle middleware tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Http/ThrottleRequestsTest.php)

To count only selected responses, set `CountWhen: response => response.StatusCode == 404` on an `HttpRateLimit`. The route runs before this predicate evaluates. Set `RejectionResponse` to return a custom `IResult` when that limit blocks the request.

## Validation

`LaravelDotnet.Validation.JsonValidator` takes a dictionary of field names and Laravel rule strings. Build the validator once and call `Validate(JsonElement)` with each JSON object or array. The result is a fresh message bag. Field names support dotted paths, wildcard segments such as `people.*.name`, and escaped literal dots and asterisks.

```csharp
var validator = new JsonValidator(new Dictionary<string, string>
{
    ["people"] = "required|array",
    ["people.*.name"] = "required|string",
    ["notify"] = "sometimes|boolean:strict"
});
var errors = validator.Validate(input);
```

For a JSON endpoint, attach the rules with `WithJsonValidation`. The handler receives the already-bound JSON after validation succeeds. Invalid fields produce HTTP 422 with a summary in `message` and per-field messages in `errors`.

```csharp
app.MapLaravelPost("/orders", (JsonElement input) => Results.Ok(input.GetProperty("name")))
    .WithJsonValidation(new Dictionary<string, string> { ["name"] = "required|string" });
```

The current rules are `required`, `present`, `filled`, `string`, `array`, `boolean` (also `bool`), `boolean:strict`, `integer` (also `int`), and `numeric`. Both numeric rules accept a `:strict` modifier. With `min`, `max`, `size`, and inclusive `between`, a numeric rule compares the value, a list or map is measured by item count, and text is measured in Unicode code points. Use `sometimes`, `nullable`, and `bail` to control when rules run. Rule declarations are checked when the validator is constructed. [Laravel validation tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationValidatorTest.php)

`LaravelDotnet.Support.MessageBag` groups messages by field. `errors.Add("users.0.email", "Enter an email address.")` records a message. `errors.First("users.*.email")` returns the first match and `errors.Match("users.*.email")` retains the matching field names. Pass a format such as `":key: :message"` for display. `ToDictionary()` and `ToJson()` return the raw grouped messages.

## Verify the port

From the repository root, use the SDK version in [global.json](global.json).

```sh
dotnet restore --locked-mode
dotnet test --no-restore -c Release
```

The suite runs every row of the pinned Laravel route URI provider, named URL generation cases, and HTTP requests through loopback Kestrel. After restore, the tests run locally with the checked-in fixtures.

## Refresh reference cases

With PHP 8.2+ CLI, PowerShell 7.3+, and network access, run either command from the repository root. Supply `-Php <executable>` if PHP is outside your PATH.

```powershell
./tools/fixtures.ps1 -Check   # Compare against the checked-in JSON
./tools/fixtures.ps1          # Regenerate it
```

The [upstream pin](tools/upstream.json) identifies the Laravel release, commit, and source hashes. The route exporter verifies Laravel's own data provider against the PHP parser. The numeric exporter runs the pinned PHP validation methods against the same JSON inputs exercised by .NET. Use -Suite route-uri or -Suite numeric-validation to refresh a single suite. To advance the pin, review the upstream changes, update the commit and hashes, regenerate the fixtures, and inspect the diff. The [CI workflow](.github/workflows/verify.yml) checks fixture equality and runs the .NET suite on pushes and pull requests. The [Laravel license](LICENSE.laravel.md) accompanies the ported behavior and test data.

## Porting the next behavior

Work one observable contract at a time. Select a case from the pinned Laravel tests, express its inputs and expected result, implement the C# API, and exercise it from an application. Reuse data providers directly where possible. For tests that boot a PHP application, translate the scenario and assertions into a .NET integration test and record the upstream method it covers.

After pushing the feature branch and opening its pull request, run `./tools/complete-port-pr.ps1 -Number 123` with the GitHub CLI authenticated. The command waits for the PR's verification workflow and all reported checks, rebase merges the tested commit, fast-forwards the checkout, and cleans up the merged branch. Rerunning it after a successful merge resumes cleanup. It preserves branch tips that have advanced since the merge.

The named URL cases cover named and positional values, request-scoped defaults, trailing optional segments, extra query values, escaping, and generation errors. Models implement `IUrlRoutable.GetRouteKey(string? bindingField)` to participate in URL generation. A link to `{post:slug}` asks the model for its slug. An unqualified placeholder or query entry uses the default key. [Upstream URL generator tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Routing/RoutingUrlGeneratorTest.php)

## License

LaravelDotnet is distributed under the [MIT License](LICENSE). Code and test cases adapted from Laravel retain Taylor Otwell's [upstream MIT notice](LICENSE.laravel.md).
