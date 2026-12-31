# URI values

`LaravelDotnet.Support.UriValue` provides Laravel's URI value behavior in the CLR. `Stringable.ToUri()` constructs it directly from the facade's bytes.

```csharp
var uri = UriValue.Of("https://user:password@EXAMPLE.com:443/docs?version=1#intro");
uri.Scheme(); // "https"
uri.Host();   // "example.com"
uri.Port();   // null: the default HTTPS port is omitted
uri.Path();   // "docs"
uri.Origin(); // "https://example.com"
uri.WithPath("new/path").WithoutFragment().Value();
// "https://user:password@example.com/new/path?version=1"

Str.Of("See {https://laravel.com/docs}").Between("{", "}").ToUri();
```

Accessors include `Authority`, `Scheme`, `User(withPassword: false)`, `Password`, `Host`, `Port`, `Origin`, `Path`, `PathSegments` and `Fragment`. `RawPath` retains its leading/trailing separators, while `Path()` trims `/` from both ends and returns `/` for an empty path. Segments return a Collection. Missing components remain distinct from present empty components. Ports use nullable `long` to retain PHP-sized integers and the reference engine's range.

`Value()` and `ToString()` return the encoded URI, `ToStringable()` returns a new fluent string, and `IsEmpty()`/`IsNotEmpty()` check the URI value. URI parsing preserves dot segments and existing percent escapes. Scheme/host normalization, default ports, registered scheme constraints, IPv4/IPv6/IPvFuture authorities, IDN hostnames, file volumes, mailto headers, data URLs, URNs and blob origins follow the reference cases. Internal spaces are encoded; control characters and surrounding whitespace are rejected. Laravel's browser-style authority backslash normalization applies to HTTP, WebSocket and FTP schemes. Other backslashes remain component data and are encoded.

`WithScheme`, `WithUser`, `WithHost`, `WithPort`, `WithPath`, `WithFragment` and `WithoutFragment` return independent values. Component changes validate the resulting URI and retain the original. `WithPath` ensures a single leading slash, matching Laravel's prefix helper. Constructor parsing preserves existing multiple slashes. Derived classes can override `New(UriValue)` and use the copy constructor to retain their subclass factory and component presence exactly, including a missing username with a present password.

String APIs require valid UTF-16. The byte-span constructor and `WithHost`, `WithUser`, `WithPath` and `WithFragment` byte overloads preserve raw component bytes; host syntax still has to be valid. `DecodeUtf8()` returns bytes after Laravel's query-only raw URL decoding, retaining the fragment. `Decode()` strictly decodes that result and throws `DecoderFallbackException` when the decoded query is malformed UTF-8. Plus signs are preserved. Empty query-data names retain the upstream no-decoding behavior.

`UriValue` implements `IHtmlable`, ASP.NET Core `IHtmlContent`, and the framework's `IJsonSerializable`. HTML writing uses the URI string, matching `ToHtml()`. The built-in JSON converter serializes a base URI value as a string and reads string tokens. Register `UriValueJsonConverter` in `JsonSerializerOptions.Converters` when serializing a concrete derived type; derived JSON readers require their own converter.

`Query()` returns a `UriQueryString` tied to this immutable URI. `Value()` retains the encoded query, `Decode()` decodes percent escapes without treating `+` as a space, and `ToArray()` parses nested bracket keys without mangling dots, spaces or literal asterisks. Repeated scalar keys use their last value. Array appends retain PHP integer-key behavior. `DecodeUtf8()` returns raw decoded bytes; `ToArrayUtf8()` returns a `PhpValueArray` with integer or byte-string keys and raw byte-string values. Text maps use string keys and decode valid UTF-8 values to strings, retaining invalid UTF-8 values as byte arrays. Invalid UTF-8 keys require the raw array API.

```csharp
var source = UriValue.Of("https://example.com/?tags[]=first&filter[name]=Taylor#intro");
source.Query().Get("filter.name"); // "Taylor"
source.Query().String("filter.name").Upper().Value(); // "TAYLOR"
source.PushOntoQuery("tags", new[] { "first", "second" })
    .WithQuery(new Dictionary<string, object?> { ["filter.role"] = "developer" })
    .WithoutQuery("filter.name").Query().Decode();
// "tags[0]=first&tags[1]=second&filter[role]=developer"
```

`WithQuery` merges dotted paths, `ReplaceQuery` replaces all query data, `WithQueryIfMissing` preserves existing keys, and `WithoutQuery` removes selected keys. Asterisks in mutation paths are literal. `PushOntoQuery` appends values and deduplicates an existing list using PHP string comparison; associative arrays retain string keys and reindex numeric spread keys. A missing parameter preserves the supplied array's keys. Null values and empty arrays produce no encoded pair; an empty query removes the `?`. Top-level `IUrlRoutable` values supply their route keys. Query mutations preserve the fragment, original URI and subclass factory. Dictionary and `PhpValueArray` inputs support ordinary text and lossless binary-key updates respectively.

Query data access includes `All`, `Get`, `Has`, `Exists`, `Missing`, `HasAny`, `Filled`, `IsNotFilled`, `AnyFilled`, `Only`, `Except`, `Array` and `Collect`. `Get` expands wildcard paths and `{first}`/`{last}`; prefix those special segments with `\` to read a literal key. Existence checks use literal asterisks and prioritize exact dotted keys, while `Get` traverses dotted paths. `Only` follows `Get`; `All(keys)` follows Laravel's exact-key selection. `String`/`Str` return fluent strings. `Integer`, `Float`, `Boolean` and `Clamp` share the framework's PHP conversions and strict validation. Numeric and boolean `OrElse` overloads accept lazy fallbacks; `String`/`Get` accept `Func<object?>` fallbacks. `WhenHas`, `WhenFilled` and `WhenMissing` return the callback result or the query receiver according to Laravel's truthiness rules. Parsed arrays are fresh snapshots, including binary values.

`Uuid(key)` returns a nullable `Guid`; `Ulid(key)` returns the framework's nullable `Ulid` value. Missing or empty values return null. Malformed nonempty identifiers throw `FormatException`. Nested keys use the same traversal rules as other query accessors.

`Enum<T>(key, fallback)` and `Enums<T>(key)` read declared enum members. String-backed members use `JsonStringEnumMemberName` attributes, following the framework's existing enum convention; other CLR enums use their integer backing values. `Enums` retains the keys of valid members, including members backed by zero. `Enum` accepts a lazy fallback overload. `WhenEnum<T>` passes the matched member to a callback and follows the other conditional accessors' return rules. Runtime `Type` overloads provide the same behavior; non-enum types return the fallback or an empty result, without converting the input. CLR enums always have an integer backing type, so PHP unit enums are represented as unsupported types in the reference replay. Unmatched backing values return the fallback; an incompatible backing type throws `ArgumentException`, matching PHP's type-error path. Integer-backed lookups accept numeric strings with PHP's integer/float-string coercion and signed 64-bit bounds. Empty values use the fallback even for an enum member backed by an empty string.

```csharp
var query = UriValue.Of("/?state=active&days[work]=1&days[rest]=0").Query();
query.Enum<State>("state");
query.Enums<DayOfWeek>("days"); // work: Monday, rest: Sunday

enum State { [JsonStringEnumMemberName("active")] Active, [JsonStringEnumMemberName("closed")] Closed }
```

`UriValue` implements ASP.NET Core `IResult`: returning a URI from a minimal API produces a 302 redirect to its encoded value. `ToResponse()` returns a `UriRedirectResponse` with the target, status, content type and Symfony-compatible escaped HTML content. Execution writes the `Location` and `Cache-Control: no-cache, private` headers. Empty URI values cannot be redirect targets and throw `ArgumentException`. The request argument to `ToResponse` is optional and unused, matching Laravel's URI response behavior.

`Dump(extraValues)` sends the encoded URI string and any extra values to `VarDumper`, retaining the receiver and normal dump-label ordering. URI macros use the generated `Macro`, `HasMacro`, `FlushMacros`, `Mixin`, `InvokeMacro` and `InvokeMacroStatic` API, with an independent URI registry and runtime receiver binding. Shared `When`, `Unless` and `Tap` extensions also apply to URI values. `Tap` retains its original receiver even when a callback returns a changed immutable URI; use the result of `When` or a direct mutation when selecting a new value.

`To(path)`, `Route(name, parameters, absolute)`, `SignedRoute(name, parameters, expiration, absolute)`, `TemporarySignedRoute(name, expiration, parameters, absolute)` and `Action(action, parameters, absolute)` resolve an `IUriUrlGenerator` and parse its URL into a URI value. The generator receives the arguments unchanged, including enum names, action arrays, nullable parameters, expiration values and the absolute flag. Overloads that omit parameters supply an empty dictionary; explicitly passing null preserves null. Temporary signed routes delegate to the generator's `SignedRoute` operation.

Configure `SetUrlGeneratorResolver(() => generator)` or use `WithUrlGenerator`/`WithUrlGeneratorAsync` for a scoped operation. The setter returns the previous resolver and accepts null to reset it. Each factory resolves afresh. Settings use `AsyncLocal` to avoid leaking request-specific providers across concurrent .NET execution flows, and scoped helpers restore the previous provider after exceptions. Calling a factory without a provider throws `InvalidOperationException`. The provider owns URL generation, parameter binding, signing, expiration interpretation and controller lookup; `IUriUrlGenerator` is the four-operation adapter used by URI factories, rather than the complete Laravel routing generator. An ASP.NET generator adapter remains separate routing work. Static factories produce `UriValue`; derived callers can use its copy constructor.

`Date(key, format, timezone)` returns a nullable immutable `DateTimeOffset`, with missing/empty query values returning null. Date creation shares the fluent string parser, PHP format handling and pinned timezone rules documented in [date values](date-values.md). `Interval(key, unit)` returns an immutable `CalendarInterval`, preserving calendar components and optional unit conversion; see [interval values](interval-values.md). `RawQuery` exposes the encoded query component directly. Process-terminating PHP debugging (`dd`) is not exposed by the CLR URI API.

The `uri-values` suite records complete original methods for empty values, origins, fragments, fluent conversion, segments and authority backslashes, plus constructor/component matrices. The `stringable` suite replays the complete original `testToUri`. Coverage includes all byte values, all registered schemes, immutable component changes, URI state validation, encoded hosts, Unicode, IPvFuture/IPv6 zones and special-scheme inputs. CLR checks cover subclass/copy semantics, JSON, HTML, strict text boundaries and raw query decoding.

`uri-schemes` generates the embedded default-port/type/origin table from pinned League URI source. Regenerate or verify with `./tools/fixtures.ps1 -Suite <name> -Php <pinned-php> [-Check]`. The URI exporter requires PHP 8.4.29, verifies the installed Laravel source and League URI commit, and runs the original assertions. Host IDN conversion uses .NET's `IdnMapping`. League URI 7.10.1 and its URI interfaces retain their [MIT notices](../LICENSE.uri.md); Laravel's notice is also included in the package.

`uri-query` covers 804 parsing cases, including every byte in scalar values and root/nested keys. `uri-query-interactions` runs 31 complete original Laravel methods and additional lookup/update/push matrices, with all-byte scalar access, lazy fallback calls and conditional callback inputs. It checks installed URI/query/trait/parser sources against their pins. CLR checks also cover binary-key updates, route models, independent snapshots and subclass factories. PHP's array-to-string warnings in nested-list uniqueness cases are recorded with the reference observations; the resulting string-comparison behavior is preserved.

`uri-query-identifiers` adds all five original UUID/ULID/enum methods, plus nested identifiers, enum byte values, numeric coercion/overflow and keyed enum arrays. Its 376 scenarios record PHP's float-string precision notices while checking the resulting enum value or type error. CLR tests cover the generic APIs, zero-valued members, lazy fallbacks and runtime types.

`uri-hooks` runs the complete original URI macro test and additional macro/dump/redirect cases against pinned Laravel and Symfony sources. It checks response status, location, cache control, content type and exact HTML content. CLR integration checks cover actual minimal API redirects, shared conditional/tap extensions, runtime macro receivers and dump-handler replacement/failures. The reference runtime includes pinned Illuminate HTTP/session packages; no PHP dependency is required by a .NET application. The redirect template retains Symfony's [MIT notice](../LICENSE.symfony.md).

`uri-url-factories` replays the complete original special-URL method against its original custom generator, then records default and explicit argument forwarding for every factory. CLR tests verify per-call resolution, normal URI validation, exception restoration and concurrent async scopes.
