# Routing and model binding

## Named URLs

The [quick start](../README.md) registers a named post route and a redirect to it. Give a route a name with `WithName`, then call `HttpContext.RouteUrl` with named values. It defaults to an absolute URL using the request's scheme, host, and path base. Pass `absolute: false` for a root-relative path. Extra named values become query parameters. A missing required value raises an exception identifying the route and parameters.

Pass a scalar for a single route parameter or a collection of positional values in template order. Use `named` to supply named values alongside the collection. For a route named `posts.comment` with template `/posts/{post}/comments/{comment?}`, the following call returns `/posts/42/comments/7?page=2&preview`.

```csharp
context.RouteUrl("posts.comment", [42, 7, "preview"], absolute: false, named: new { page = 2 });
```

In middleware or a handler, call `context.SetRouteUrlDefaults(new { tenant = "acme" })` to supply a default for `{tenant}` throughout the current request. Explicit values take precedence. For a binding field such as `{tenant:slug}`, use a dictionary with the key `"tenant:slug"`. Defaults apply only to parameters declared on the destination route.

The named URL cases cover named and positional values, request-scoped defaults, trailing optional segments, extra query values, escaping, and generation errors. Models implement `IUrlRoutable.GetRouteKey(string? bindingField)` to participate in URL generation. A link to `{post:slug}` asks the model for its slug. An unqualified placeholder or query entry uses the default key. [Upstream URL generator tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Routing/RoutingUrlGeneratorTest.php)

## Methods, fallbacks, and redirects

Use `MapLaravelPost`, `MapLaravelPut`, `MapLaravelPatch`, `MapLaravelDelete`, `MapLaravelOptions`, or `MapLaravelQuery` for a specific HTTP method. Use `app.MapLaravelMatch("/webhook", ["GET", "POST"], handler)` to share a handler across methods. Including GET also enables HEAD. `MapLaravelAny` accepts the eight verbs in Laravel's router, including QUERY.

Use `app.MapLaravelFallback(() => Results.Text("Page missing", statusCode: 404))` to handle unmatched GET and HEAD requests. Applying it to `app.MapGroup("/prefix")` scopes the fallback to that prefix. Ordinary routes, including catch-all routes, take precedence regardless of registration order. [Laravel fallback tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Routing/FallbackRouteTest.php)

Register `app.MapLaravelRedirect("users/{user}", "/members/{user}")` for a 302 redirect. Use `MapLaravelPermanentRedirect` for 301 or pass an explicit redirect status. Destination path parameters use matching source names, including optional parameters. Relative destinations produce relative Location headers. CI imports every row of the [Laravel redirect route provider](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Routing/RouteRedirectTest.php).

## Constraints and names

Constrain a route or group with `WhereNumber("id")`, `WhereAlpha`, `WhereAlphaNumeric`, `WhereUuid`, or `WhereUlid`. Use `WhereIn("format", "json", "csv")` for alternatives or `Where("code", "[A-Z]{2}")` for a .NET regular expression. Matching covers the whole parameter, and a rejected value can match another endpoint. [Laravel route registration tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Routing/RouteRegistrarTest.php)

For a group of named routes, `app.MapGroup("/api").WithNamePrefix("api.")` turns a child named `users` into `api.users`. Prefixes compose across nested groups. Include the separator in the prefix. Use `AppendName` to build a route name in pieces and `context.CurrentRouteName()` to read the selected endpoint's name.

Use `context.RouteIs("admin.*", "dashboard")` to match the current route name. The same wildcard matching is available through `LaravelDotnet.Support.Str.Is(pattern, value)` and `Str.IsAny(patterns, value)`. An asterisk matches any number of characters. Pass `ignoreCase: true` when using the string helpers for case-insensitive matching. [Laravel string tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Support/SupportStrTest.php)

Use `context.HasNamedRoute("users", "posts.show")` to check that all supplied route names exist. The lookup includes group prefixes and works for routes with required parameters.

## Resource routes

`MapLaravelResource` registers the supplied handlers under Laravel's conventional action names. By default the member parameter is the English singular of the resource name, with hyphens converted to underscores. For example, `people` produces `{person}` and `foo-bars` produces `{foo_bar}`. Use the overload with an explicit parameter to customize it or specify a binding field. This example registers `posts.index` and `posts.show`.

```csharp
app.MapLaravelResource("posts", "post:slug", new ResourceActions(
    Index: () => "All posts",
    Show: (string post) => $"Post {post}"));
```

Supply `Create`, `Store`, `Edit`, `Update`, and `Destroy` handlers for the other five actions. Update accepts PUT and PATCH. `MapLaravelApiResource` registers the API actions and omits the create and edit pages. Use the returned route group to apply common metadata or endpoint filters.

For a single resource at a fixed URL, use `MapLaravelSingleton("avatar", actions)`. Its default actions are show, edit, and update. `SingletonMode.Creatable` adds create, store, and destroy. `SingletonMode.Destroyable` adds destroy. `MapLaravelApiSingleton` applies the same modes and omits HTML form pages. For example, `avatar.update` accepts PUT and PATCH directly at `/avatar`. [Laravel singleton integration tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Integration/Routing/RouteSingletonTest.php)

Nest a resource under `app.MapLaravelResourceGroup("videos", "video:slug")`. Calling `MapLaravelSingleton("thumbnail", actions)` on that group gives `videos.thumbnail.show` the path `/videos/{video}/thumbnail`. Named links and incoming model resolution both use the parent's slug. Resource groups can nest multiple levels.

To change generated names, set `ResourceActions.ResourceName` for the entire resource or supply a `Names` dictionary for individual actions. For example, mapping `"show"` to `"profile"` lets a handler generate the resource's URL with `context.RouteUrl("profile")`. Unchanged actions retain their conventional names.

To localize form page paths, configure `ResourceVerbs` before building the application. For example, `builder.Services.Configure<ResourceVerbs>(verbs => verbs.Edit = "modifier")` makes `posts.edit` generate `/posts/{post}/modifier`. The same options apply to singleton routes.

For conventional nested parameters, use a dotted declaration such as `MapLaravelApiResource("posts.comments", actions)`. It registers paths under `/posts/{post}/comments` with names such as `posts.comments.index`. A slash prefix such as `admin/posts.comments` changes the path while preserving those names.

Set `ResourceActions.Shallow` to `true` on a dotted resource to keep its collection routes under the parent and give each member a shorter URL. For `posts.comments`, `posts.comments.index` uses `/posts/{post}/comments` and `comments.show` uses `/comments/{comment}`. URL prefixes and conventions on the returned group apply to both.

## Route metadata

Call `WithRouteMetadata` on a route or group to attach a dictionary of application data. Child routes inherit the group's fields. Nested dictionaries merge by key, and a child list replaces the inherited list. Call `SetRouteMetadata` to replace all inherited fields. Handlers can read a dotted path such as `context.GetRouteMetadata("head.title", "Home")` or get a copy of the entire dictionary with `context.GetRouteMetadata()`. [Laravel route metadata tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Routing/RouteRegistrarTest.php)

## Resolve a model from a route

Register an `IRouteModelResolver<Post>` in dependency injection and declare a `RouteModel<Post>` handler parameter. The resolver receives the URL value, the optional binding field, and the request cancellation token. Return a model on success or null when the record is missing.

```csharp
builder.Services.AddScoped<IRouteModelResolver<Post>, PostResolver>();
// After building the app
app.MapLaravelGet("/posts/{post:slug}", (RouteModel<Post> post) => post.Value);
```

A missing model returns HTTP 404 before the handler runs. Set a route-specific response with `.WhenModelMissing(context => Results.Redirect("/posts"))`. For an optional segment, a nullable wrapper lets the handler distinguish an omitted segment from a lookup that failed.
