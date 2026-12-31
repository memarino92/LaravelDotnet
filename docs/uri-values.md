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

The URI query-data wrapper/mutators, URL-generator factories, redirect response integration and trait hooks are subsequent porting work. `RawQuery` exposes the encoded query component in the current value layer.

The `uri-values` suite records complete original methods for empty values, origins, fragments, fluent conversion, segments and authority backslashes, plus constructor/component matrices. The `stringable` suite replays the complete original `testToUri`. Coverage includes all byte values, all registered schemes, immutable component changes, URI state validation, encoded hosts, Unicode, IPvFuture/IPv6 zones and special-scheme inputs. CLR checks cover subclass/copy semantics, JSON, HTML, strict text boundaries and raw query decoding.

`uri-schemes` generates the embedded default-port/type/origin table from pinned League URI source. Regenerate or verify with `./tools/fixtures.ps1 -Suite <name> -Php <pinned-php> [-Check]`. The URI exporter requires PHP 8.4.29, verifies the installed Laravel source and League URI commit, and runs the original assertions. Host IDN conversion uses .NET's `IdnMapping`. League URI 7.10.1 and its URI interfaces retain their [MIT notices](../LICENSE.uri.md); Laravel's notice is also included in the package.
