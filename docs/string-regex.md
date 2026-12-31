# Regex matching, extraction and replacement

`Str.Match`, `Str.MatchAll` and `Str.IsMatch` use PHP-delimited PCRE patterns. Stringable exposes the same operations; its `Match` returns a new Stringable, while `MatchAll` returns a Collection and `IsMatch`/`Test` return booleans.

```csharp
using LaravelDotnet.Support;

var first = Str.Match("/foo (.*)/", "foo bar"); // bar
var values = Str.MatchAll("/f(\\w*)/", "bar fun bar fly"); // un, ly
var fluent = Str.Of("foo bar").Match("/foo (.*)/").Upper(); // BAR
var matches = Str.IsMatch(new[] { "/missing/", "/bar/" }, "foo bar"); // true
```

`Match` chooses capture group 1 when PHP includes that group in the result; otherwise it chooses the complete match. A trailing optional group that did not participate is absent, so `Str.Match("/a(b)?/", "a")` returns `"a"`. An unmatched group before a later participating group is included as an empty string, so `Str.Match("/(x)|(a)/", "a")` returns `""`.

`MatchAll` returns capture group 1's column whenever the pattern declares a capture group, including empty values for unmatched optional captures. With no captures, it returns the complete matches. Thus `Str.MatchAll("/a(b)?/", "a")` contains one empty string. Named captures, duplicate names and branch-reset groups follow their numeric capture indices.

A missing match or invalid pattern produces an empty string or empty Collection. `IsMatch` tests whether a match succeeded, so an empty extraction result can still have a true predicate. If a later match hits an engine limit, `MatchAll` preserves the values already accumulated, as Laravel does. No-match and engine-error outcomes do not emit PHP diagnostics through the CLR API.

## Byte and scalar values

`Str.MatchUtf8(pattern, bytes)` returns the selected bytes directly. `Str.MatchAllUtf8(pattern, bytes)` and `Stringable.MatchAllUtf8(pattern)` return lists of independent byte arrays. `Stringable.Match` retains bytes in its returned facade, so Base64 conversion remains lossless even for malformed UTF-8.

Text APIs decode extracted values as strict UTF-8 and throw `DecoderFallbackException` for malformed results. Static text subjects accept null as an empty string. `Str.IsMatch` accepts scalars, Stringable values and raw byte arrays; scalar formatting follows `Str.Of`. `Str.IsMatchUtf8` accepts the subject bytes explicitly.

`IsMatch` accepts a scalar pattern or an iterable of patterns. Keyed collections contribute their values. Iteration stops at the first match and disposes the iterator; source exceptions propagate. An empty pattern list returns false. Invalid patterns return false individually, so a later valid pattern can still match.

The shared matching cursor preserves PHP's empty-match retry behavior and line-feed newline default. The `/u` modifier validates UTF-8 and advances by characters. Inline `(*UTF)` without `/u` retains PHP's unchecked byte-wise advancement. Use `/u` when UTF subject bytes need validation. The cursor retains the [PHP runtime notice](../LICENSE.php.md); the engine retains the [PCRE notices](../LICENSE.pcre.md).

## Replacing matches

`Str.ReplaceMatches(pattern, replacement, subject, limit)` accepts a string or iterable of patterns and a scalar or iterable of replacement values. Pattern and replacement iterables are materialized once. Each pattern transforms the previous result in order. A missing replacement for a later pattern is empty; excess replacements are ignored. A scalar pattern with an array replacement throws `ArgumentException`.

String subjects return `string?`, with null for pattern or engine errors. Array subjects use the object overload and retain their keys; failed entries are omitted. List-shaped outputs return string arrays, while keyed outputs return dictionaries. Null text subjects are treated as empty strings. Any negative limit means unlimited replacement, and zero means no replacement. The limit resets for every pattern and subject; patterns are still validated when the limit is zero.

Templates recognize `$0`, `$1` through `$99`, backslash-number references and braced `${1}` references. At most two digits form a reference, so `$100` is group 10 followed by `0`. Missing groups become empty strings. Named replacement tokens such as `${name}` stay literal. Backslashes can escape a backslash or dollar sign.

```csharp
var value = Str.ReplaceMatches(new[] { "/bar/", "/baz/" },
    new[] { "XXX", "YYY" }, "foo bar baz"); // foo XXX YYY
var doubled = Str.ReplaceMatches("/(\\d+)/",
    captures => long.Parse(captures["1"]) * 2, "foo 123"); // foo 246
var fluent = Str.Of("Hello world!")
    .ReplaceMatches("/world/", captures => captures["0"].ToUpperInvariant());
```

Callbacks receive an `IReadOnlyDictionary<string, string>` with numeric capture keys such as `"0"` and `"1"`, plus named aliases in PHP order. Trailing unmatched groups are omitted, while intermediate unmatched groups are empty. Duplicate names use the last participating group. Callback results are literal output and do not expand replacement references. Null and false become empty strings, numbers use PHP scalar formatting, and array results become `"Array"`. Callback exceptions propagate.

`ReplaceMatchesUtf8` accepts subject bytes and returns nullable bytes. It supports raw replacements and callbacks with `IReadOnlyDictionary<string, byte[]>` captures. Callback results can include byte arrays or Stringable values. `ReplaceMatchesManyUtf8` accepts a keyed dictionary of byte-array subjects and returns successful entries with their original keys. Output and capture arrays are independent copies. Subjects are snapshotted before callbacks, so changing a receiver or source byte array cannot change matching already in progress.

Text callbacks and text outputs decode strict UTF-8; malformed captures or results throw `DecoderFallbackException`. Raw APIs retain those bytes. `Stringable.ReplaceMatches` returns a new facade and preserves its subclass factory; a failed replacement becomes an empty facade. Its `ReplaceMatchesUtf8` callback variant exposes raw captures. The original facade remains unchanged unless the callback explicitly mutates it.

## Reference tests

`string-regex` executes both complete `SupportStrTest.testMatch` and `testIsMatch` methods from the pinned Laravel revision. Its matrices cover optional/named/duplicate captures, branch resets, modifiers, empty matches, newline directives, invalid patterns, partial engine errors and every leading byte. The fixture records native error codes and diagnostics alongside byte results. The `stringable` fixture additionally replays the complete facade `testMatch` method.

Regenerate or check the data with `./tools/fixtures.ps1 -Suite string-regex [-Check]` and `-Suite stringable [-Check]`, using the pinned PHP runtime. The local PR completion gate checks generated forwarding methods, executes the full Release suite and verifies the packaged consumer before merging.

`string-regex-replacement` executes the complete static replacement method and records 8,552 calls, including callback captures, return values, order, native error codes and diagnostics. Its matrices cover templates, named captures, limits, scalar coercion, pattern/subject arrays, partial engine errors and every byte. The facade replay includes its complete replacement method. Generate or check this fixture with `./tools/fixtures.ps1 -Suite string-regex-replacement [-Check]`.
