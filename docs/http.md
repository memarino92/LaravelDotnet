# HTTP requests

## Paths and URLs

Import `LaravelDotnet.Http` for request path helpers. `request.LaravelPath()` strips surrounding slashes, returning `/` for the root. `DecodedPath()` decodes the application-relative path once, `Segment(1)` reads its first nonempty segment, and `PathIs("posts/*", "/")` tests wildcard patterns. Query strings and the application's mount path are excluded. [Laravel request tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Http/HttpRequestTest.php)

`request.LaravelUrl()` returns the absolute URL without the query. Use `FullUrl()` for its normalized query, `FullUrlIs(patterns)` for matching, and `FullUrlWithQuery` or `FullUrlWithoutQuery` to generate a modified URL. `Arr.Query` encodes dictionary and list values using bracket notation and RFC 3986 escaping.

## Content negotiation

Use `request.IsJson()` to check the incoming content type. For response negotiation, `request.Prefers("html", "json")` returns the best offered format, `Accepts` tests media types and wildcards, and `ExpectsJson` also accounts for AJAX and PJAX. CI imports Laravel's content preference data provider directly.
