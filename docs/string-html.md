# HTML values and tag removal

`Stringable.ToHtmlString()` wraps the current text in `LaravelDotnet.Support.HtmlString`. The value implements both the Laravel-style `IHtmlable` contract and ASP.NET Core's `IHtmlContent`, so Razor and `HtmlContentBuilder` can render it as trusted HTML.

```csharp
using LaravelDotnet.Support;

var html = Str.Of("<h1>Test String</h1>").ToHtmlString();
string? markup = html.ToHtml();
bool empty = html.IsEmpty();
```

`HtmlString` preserves whitespace and markup. A null constructor value remains null through `ToHtml()`, becomes an empty string through `ToString()`, and counts as empty. An empty string also counts as empty; spaces and `"0"` count as content. `IsNotEmpty()` delegates to the emptiness predicate. The protected `Html` property and virtual methods support derived values.

`WriteTo` uses ASP.NET Core's HTML writer behavior and the virtual `ToHtml()` result. Its content is written without additional encoding. Use ordinary encoded text when displaying untrusted text; allowed raw markup is an explicit rendering choice.

`Stringable.ToHtmlString` decodes strict UTF-8. Malformed source bytes throw `DecoderFallbackException`. The standalone HTML value accepts nullable CLR strings.

## Removing tags

`Stringable.StripTags(allowedTags)` removes HTML and PHP tags while retaining text. It returns a new facade through the subclass factory. The original bytes stay unchanged.

```csharp
var text = Str.Of("before<br>after").StripTags(); // beforeafter
var kept = Str.Of("<strong>before</strong><br>after")
    .StripTags(new[] { "br" }); // before<br>after
var alsoKept = Str.Of("<b>a</b><i>b</i>").StripTags("<b>"); // <b>a</b>b
```

The allowed set can be null, a string such as `"<b><br>"`, or an iterable of tag names such as `["b", "br"]`. Iterable keys are ignored. A plain string `"b"` does not allow the `<b>` element; use the bracketed string or a name list. Tag-name matching folds ASCII case. Raw byte arrays are accepted for the allowed string and for individual names.

Tag processing follows the pinned PHP state machine for comments, declarations, processing instructions, quotes, nested delimiters, incomplete markup and null bytes. It retains raw byte results, including malformed UTF-8. Allowed elements retain attribute text under PHP's parsing rules. Use a dedicated sanitizer when validating untrusted markup. Tag removal performs no entity decoding or whitespace normalization.

Word-preserving `Str.Limit` uses the same parser with no allowed tags. Its reference tests run alongside the fluent helper tests when this parser changes.

## Reference tests and generation

The `string-html` fixture executes all four complete methods from Laravel's `SupportHtmlStringTest.php`, records additional nullable/Unicode values, and exports 8,971 tag-removal cases. The matrix covers allowed-set forms, every byte, long tag buffers and seeded malformed-markup transitions. It validates the installed HTML and Stringable sources against the pinned revision. The shared Stringable replay also executes both original HTML helper methods, bringing its coverage to 129 complete methods.

Generate or check the fixtures with `./tools/fixtures.ps1 -Suite string-html [-Check]` and `-Suite stringable [-Check]` using the pinned PHP runtime. CLR integration tests exercise ASP.NET Core rendering, subclass factories, protected value customization and strict text boundaries. The package consumer renders and strips markup through the distributable package.

The parser adaptation retains the [PHP runtime notice](../LICENSE.php.md), and the Laravel value/API adaptations retain the [Laravel notice](../LICENSE.laravel.md).
