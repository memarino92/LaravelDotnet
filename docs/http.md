# HTTP requests

## Sessions

`Put(values)` writes multiple keys, including dotted paths. `Replace(values)` updates those keys while preserving the rest of the session, as in Laravel. `Only(keys)` selects top-level keys; `Except(keys)` copies session data with selected top-level or dotted paths removed. Neither selection changes the session.

`Remember<T>(key, factory)` stores and returns the factory result when a value is missing or null. Existing values, including false and zero, skip the factory. `Increment` and `Decrement` update and return signed 64-bit counters, starting at zero for missing or null values; overflow throws. These operations use ASP.NET Core session's request consistency and do not add cross-request atomic locking. `Remove<T>` retrieves and removes a value, like `Pull<T>`.

`Exists(keys)` requires all keys to exist, including null values. `Has(keys)` requires all values to be non-null; `HasAny(keys)` requires at least one non-null value. `Missing(keys)` reports whether any requested key is absent. These behaviors follow the [pinned Laravel session tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Session/SessionStoreTest.php).

`FlashInputAsync(except: ["password"])` snapshots body/query input into the next request’s old-input data, excluding uploaded files and specified keys. Read it with `GetOldInput<T>(key, fallback)` or inspect `HasOldInput(key)`. `FlashInput(values)` stores an explicit input snapshot. `RequestInput.Input()` returns body/query values without files.

Dotted keys such as `profile.name` read, write, and remove nested JSON object and indexed array values. Existing literal dotted session keys retain exact-key precedence for compatibility. Removing an interior array index preserves the remaining numeric keys, matching Laravel array semantics.

Nested session operations preserve JSON numbers without converting them to floating point. Typed decimal and unsigned integer values retain their precision when reading paths, editing neighboring fields, or selecting data.

`UseLaravelSession()` wraps ASP.NET Core session middleware and ages flash data after each request. `Flash(key, value)` keeps data through the next request. `Now` keeps it only for the current request. `Keep(keys)` preserves selected flash values, and `Reflash()` preserves all old flash values for another request. Flash tracking uses reserved _flash.new/_flash.old keys.

Configure ASP.NET Core session services/cache and call `UseSession()`. `HttpContext.LaravelSession()` exposes typed `Get`, `Put`, `Pull`, and `Push` operations, plus `Exists`, `Has`, `Missing`, `Forget`, `Flush`, and `All`. Values use JSON serialization. Exists includes stored null values, while Has excludes them.

## CSRF protection

Unsafe requests may also submit the token in the `_token` form field. JavaScript clients may copy the URL-encoded XSRF-TOKEN cookie into X-XSRF-TOKEN. The endpoint filter decodes that header when X-CSRF-TOKEN is absent.

Register `AddLaravelCsrf()` and apply `WithCsrfProtection()` to endpoints that require token validation. `HttpContext.CsrfToken()` obtains a request token, stores its antiforgery cookie, and exposes an XSRF-TOKEN cookie. Send the token in X-CSRF-TOKEN for unsafe requests. Invalid tokens return HTTP 419 before the handler runs. GET, HEAD, and OPTIONS bypass validation. ASP.NET Core manages token generation and validation.

`RequestInput.Collect()` collects the combined input. Pass one dotted path to collect its value, or an array of paths to collect the selected fields with their keys.

`input.Fluent("user")` copies a nested input map or list into Fluent attributes. Missing and null fields return an empty instance or the supplied fallback map. Call `input.Fluent()` for all input fields or pass an array of field paths to select a subset.

`request.RouteParameter("id", fallback)` reads the selected endpoint's route values. An omitted optional segment returns the fallback, which defaults to null. Before routing selects an endpoint, this method returns null.

`input.WhenEnum<Status>("status", status => Handle(status))` runs the callback only for a filled field that resolves to a declared enum value. Pass a fallback factory for missing, blank, or unrecognized values. A falsy callback result returns the input snapshot.

`input.Enum<Status>("status")` returns a defined enum value or a nullable fallback. A fallback factory runs only for a missing/blank field or a convertible backing value without a declared member. An incompatible backing argument (such as nonnumeric text for an integer enum, or an array as one enum value) throws `ArgumentException`. Native enums use their integer values. To read string values, annotate a member with `JsonStringEnumMemberName`; unannotated members of that enum use their names. `input.Enums<Status>("statuses")` retains the keys of matching entries and applies native conversion to each element; null list elements coerce to backing zero. Runtime overloads of `Enum`, `Enums` and `WhenEnum` accept a `Type` and preserve lazy defaults. A non-enum type yields the default or an empty map. All enum accessors read combined input with body precedence over query fields, excluding uploaded files.

`input.AllInput()` combines input and uploaded files recursively. Populated input values win a collision, while nulls, blank strings, and empty arrays yield to files. `AllInput("profile.name", "profile.avatar")` keeps the requested structure and includes missing keys with null values. `Only` omits missing keys. Use `Input` or `Array()` to read fields alone.

`input.File("avatar")` returns the uploaded `IFormFile` for a single field. Use `input.File("photos.0")` for a member of a bracketed file group, `input.HasFile("photos")` to check the group, and `input.AllFiles()` for the complete file map. File streams belong to the active ASP.NET Core request. Apply [uploaded-file validation](file-validation.md) to check presence, content-based MIME types, client extensions and size before an endpoint handler runs.

`input["id"]` reads an input field, then falls back to a route parameter captured with the snapshot. An explicitly null input value takes precedence. `ContainsKey` checks existence, including null values. Indexer assignment and `Remove(key)` update a literal top-level key on the active input source.

`input.Merge(values)` updates the input snapshot using dotted field names. An asterisk in a merge key is literal. `MergeIfMissing` adds keys absent from the original combined input, and `Replace` replaces the active source using the supplied top-level keys. These methods return the same `RequestInput`. GET and HEAD use the query source, while JSON and other request bodies use the body source.

`input.Keys()` lists top-level body and query keys followed by uploaded file field names. A group such as `photos[0]` and `photos[1]` contributes one file key, `photos`. An input field and a file with the same name each contribute an entry.

`request.Header("Accept", fallback)` returns the first header value. Header names are case-insensitive, and underscores resolve like hyphens. Use `request.Header()` for a snapshot containing every value under lowercase names, `request.HasHeader(name)` to test presence, and `request.UserAgent()` to read the user agent.

`request.Cookie("name", "Guest")` reads a named cookie and uses the fallback when the name is missing. `request.Cookie()` returns all cookies exposed by ASP.NET Core, and `request.HasCookie("name")` checks for an exact name match.

`input.Array()` returns all input as a dictionary. `input.Array("users")` returns one field as a PHP-style array with string keys, including `"0"`, `"1"`, and so on for indexed values. A scalar occupies key `"0"` and a missing field gives an empty dictionary. `input.Array(["users", "email"])` selects fields by name.

`input.String("name")` and its alias `input.Str("name")` return a .NET string. Text retains its original formatting. Numbers use PHP's string representation. Supply `strict: true` with a fallback to use that fallback for booleans, nulls, and arrays.

`input.WhenHas("name", value => $"Hello {value}")` runs the callback when the key exists. `WhenFilled` tests for a filled value and `WhenMissing` tests for an absent key. An optional fallback runs when the condition fails. A falsy callback result returns the input object, while a fallback result is returned directly.

After `var input = await request.ReadLaravelInputAsync()`, use `input.Uuid("id")` to read a `Guid?`. Missing and blank fields return null. A nonempty invalid value throws `FormatException`.

`input.Ulid("id")` returns a nullable `LaravelDotnet.Support.Ulid` with value equality and uppercase text formatting. It accepts lowercase input, returns null for missing or blank fields, and throws `FormatException` for malformed identifiers.

`request.BearerToken()` reads the Authorization header. It returns the text after the last case-insensitive `Bearer ` marker up to the next comma, or null when the marker is absent.

`request.IsAjax()` checks for `X-Requested-With: XMLHttpRequest`. `request.IsPjax()` checks the `X-PJAX` header using Laravel's truthiness rules. `request.IsPrefetch()` recognizes `X-Moz`, `Purpose`, and `Sec-Purpose`, including `Sec-Purpose: prefetch;prerender`.

## Paths and URLs

`request.Root()` returns the origin and the application's encoded path base. For an app mounted at `/shop`, a request to `/shop/products?page=2` returns a root ending in `/shop`.

`request.LaravelHost()` returns the lowercase hostname. `request.HttpHost()` includes a nondefault port, and `request.SchemeAndHttpHost()` includes the scheme too. For `https://example.com:8443/path`, they return `example.com`, `example.com:8443`, and `https://example.com:8443` respectively.

Import `LaravelDotnet.Http` for request path helpers. `request.LaravelPath()` strips surrounding slashes, returning `/` for the root. `DecodedPath()` decodes the application-relative path once, `Segment(1)` reads its first nonempty segment, and `PathIs("posts/*", "/")` tests wildcard patterns. Query strings and the application's mount path are excluded. [Laravel request tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Http/HttpRequestTest.php)

`request.LaravelUrl()` returns the absolute URL without the query. Use `FullUrl()` for its normalized query, `FullUrlIs(patterns)` for matching, and `FullUrlWithQuery` or `FullUrlWithoutQuery` to generate a modified URL. `Arr.Query` encodes dictionary and list values using bracket notation and RFC 3986 escaping.

## Request input

Use `await request.ReadLaravelInputAsync(context.RequestAborted)` to take a snapshot of request fields. `Input("user.name")` reads a nested value. `Input("users.*.id")` selects across a list. JSON or form fields take precedence over query fields with the same top-level key. `Query` and `Body` read their respective sources, and `AllInput()` returns a copy of the combined fields. Read the snapshot before consuming the body in a handler.

Use `Has` or `Missing` to check whether input keys exist. `Filled` treats missing values, null and blank strings as empty. Zero, false and empty lists count as filled. `Only` returns just the requested fields, rebuilding nested paths, and `Except` returns the remaining fields. Both return independent collections.

Read scalar fields with `Boolean("remember")`, `Integer("page")`, or `Float("price")`. For example, `Integer("page", null, strict: true)` returns null for `"2items"`, while `Integer("page")` returns 2. All three accessors accept a fallback for missing fields.

`input.Clamp("per_page", 1, 100, fallback: 25)` reads a numeric value and bounds it to the requested range. A missing or nonnumeric field uses the fallback, which is also bounded. This accessor returns a `double`. For integer arithmetic on an already typed value, `LaravelDotnet.Support.Number.Clamp` preserves its numeric type.

## Content negotiation

Use `request.IsJson()` to check the incoming content type. For response negotiation, `request.Prefers("html", "json")` returns the best offered format, `Accepts` tests media types and wildcards, and `ExpectsJson` also accounts for AJAX and PJAX. CI imports Laravel's content preference data provider directly.

`context.RedirectGuest("/login")` returns a redirect while storing `url.intended` in the Laravel session. For a routed GET that does not expect JSON, it stores the full current URL including query parameters. Other requests use the referrer, `_previous.url` session value, or the application root. After login or confirmation, return `context.RedirectIntended("/fallback")`: it pulls the stored URL once and redirects there, using the fallback when absent. The default fallback is `/`. `GetIntendedUrl()` reads without consuming, and `SetIntendedUrl(url)` sets it and returns the context. Configure sessions and `UseLaravelSession`. [Laravel guest and intended redirect tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Routing/RoutingRedirectorTest.php#L69)

Both redirect methods accept status 301, 302 (default), 303, 307 or 308 and an optional header dictionary. They return ASP.NET `IResult` values, preserving supplied relative destinations rather than expanding them to absolute URLs. The generated HTML escapes the destination while the Location header retains it. Intended URLs are session data supplied by the application/guest redirect; these helpers do not impose a same-origin policy. Password-confirmation redirects use the same guest helper. [Laravel redirect session handling](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Routing/Redirector.php#L77)

Register `services.AddLaravelExceptionHandling()` and call `app.UseExceptionHandler()` before authentication and endpoints. The registered ASP.NET `IExceptionHandler` renders `AuthenticationRequiredException` as 401, `AuthorizationDeniedException` with its response status/message, Eloquent model and query record-not-found exceptions as 404, and `BadHttpRequestException` with its status. Error bodies use ASP.NET Problem Details (`application/problem+json`). Unknown exceptions are declined so other handlers or the registered generic Problem Details fallback can handle them without exposing the exception message. Responses that have already started are left to the standard middleware behavior. [Laravel exception status conversion](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Foundation/Exceptions/Handler.php#L770)

An HTML authentication failure redirects to the named `login` endpoint when available; JSON requests receive 401. Set `LaravelExceptionHandlingOptions.LoginRoute` to another endpoint name or null to disable redirects. If the route is absent, the handler returns 401. To persist intended destinations, put `app.UseLaravelSession()` **before** `app.UseExceptionHandler()` so session lifetime wraps exception handling; without an active session, the login redirect still works without storing an intention. The guest-redirect helper recognizes the original endpoint from ASP.NET's exception feature after routing metadata is cleared. Existing `.WithAuthentication` filters continue to use configured handler challenges. [Laravel unauthenticated response selection](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Foundation/Exceptions/Handler.php#L854)

## Dates and calendar intervals

`input.Date("created_at", format: null, timezone: null)` returns a nullable immutable `DateTimeOffset`. It uses the combined request input, including dotted paths, body precedence over query fields, PHP formats and numeric timestamp coercion. Missing, null and ASCII-trimmed empty scalar fields return null before resolving the format or timezone. A malformed nonempty date throws `FormatException`. Clock scopes and pinned timezone history follow the shared [date API](date-values.md).

`input.Interval("duration", unit: null)` parses ISO or English calendar components into a nullable `CalendarInterval`; supplying an `IntervalUnit` or unit name instead converts the field's numeric value into that component. Calendar years/months remain separate from fixed durations; see [interval values](interval-values.md). These accessors read a snapshot and do not mutate the request body or input bags.

The `request-temporal` fixture replays both complete original HTTP request temporal methods and native scalar/object matrices under a frozen clock. CLR integration cases exercise JSON and form bodies, query fallback, nested paths and empty-field precedence through `ReadLaravelInputAsync`.

`request-enums` replays the three complete original HTTP request enum methods and native scalar/list matrices. These include invalid backing types, integer bounds, string-backed numeric members, null list elements and byte strings. Known PHP lossy/null conversion deprecations are recorded; other diagnostics fail fixture generation.

## Request URI values

`request.Uri()` creates an immutable [UriValue](uri-values.md) from the request's full URL. It retains the application mount path, uses the normalized query string, and exposes the existing component/query transformation APIs. Each call creates a value from the current request; changing that value or the request leaves earlier values unchanged.

`FullUrl()` follows the pinned Symfony query normalizer: top-level keys sort using PHP comparison rules, binary query bytes retain percent escaping, and colliding dotted/underscored/bracketed names retain their original pair order. Bracket parsing follows PHP's array append, nesting and input-variable limits. The `request-uri` fixture replays all three original full-URL methods and checks URI creation against byte, malformed-key, duplicate/collision and numeric-key matrices.

`FullUrlWithQuery(changes)` and `FullUrlWithoutQuery(keys)` preserve binary bytes while applying PHP query-bag naming and array-merge rules. Numeric root keys are reindexed when adding values, named values overwrite by key, and removals accept literal keys or dotted paths. Changes are returned as URLs without mutating the request query. The `request-query-mutations` fixture checks all bytes in both names and values, nested removals, malformed brackets, Unicode additions, null/boolean values and native input limits.

## Request fingerprints

`request.Fingerprint()` returns Laravel's lowercase SHA-1 fingerprint of the selected route's declared method list, domain, URI template and client IP, joined with `|`. It uses `RouteEndpoint`, `IHttpMethodMetadata`, `IHostMetadata`, and `HttpContext.Connection.RemoteIpAddress`. Named route bindings are removed from the URI template before hashing. Route groups contribute their prefix; mount paths, concrete parameter values and query strings do not change the identity. Without a selected route endpoint it throws `InvalidOperationException` with Laravel's route-unavailable message.

A single `RequireHost` pattern supplies the domain component. For ASP.NET Core endpoints with multiple host patterns, the first matching host/port pattern supplies it (or the first declared pattern if an endpoint was selected manually). Endpoints without host metadata use an empty domain; those without HTTP method metadata use an empty method list. Client IP comes from the ASP.NET Core connection after configured forwarded-header middleware has run; the helper does not independently trust request headers.

The `request-fingerprints` fixture replays both original request tests and checks methods, ordering, duplicate methods, route templates, domains and IPv4/IPv6 addresses. Real Kestrel checks compare grouped GET/POST endpoints and mounted requests against recorded Laravel values.
