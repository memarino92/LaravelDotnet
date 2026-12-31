# Fluent strings

`Str.Of(value)` creates a `LaravelDotnet.Support.Stringable`. String transformations return new instances, and predicates, counts and collection operations return their corresponding typed results.

```csharp
using LaravelDotnet.Support;

var original = Str.Of(" LaravelPhpFramework ");
var slug = original.Trim().Kebab().Value(); // laravel-php-framework
var upper = original.When(true, (text, _) => text.Upper());
original.Tap(text => Console.WriteLine(text.Value()));
```

The foundation includes casing, naming, pluralization, containment, substrings, padding, replacements, trimming, excerpts, wrapping, Base64 and classifiers. The forwarding methods share the existing `Str` implementations. `CharAt` returns a Unicode scalar as a string or null when absent; `Position` returns a nullable integer. Encoding arguments use `System.Text.Encoding`, and excerpt radius and omission are typed parameters. `NewLine` uses `Environment.NewLine`.

## Text and byte values

PHP strings contain bytes. This facade preserves that representation, including malformed UTF-8, with constructors from `ReadOnlySpan<byte>` and `object`. `Str.Of` accepts strings, scalars, byte arrays and other Stringable values. Input byte arrays and Stringable values are copied. Scalar formatting follows the pinned PHP runtime.

`Value()`, `ToString()` and the implicit string conversion decode strict UTF-8 and throw `DecoderFallbackException` for malformed data. `ToBytes()` returns an independent copy. Base64 and trimming operations preserve raw bytes; casing uses the documented `Str.ConvertCase` encoding behavior. Operations that require CLR text decode before applying the helper.

`ByteLength`, `OffsetExists`, `OffsetGet`, `OffsetSet` and the byte indexer use byte offsets, including negative offsets from the end. Setting beyond the end pads with ASCII spaces. These offset writes mutate the receiver; previously transformed copies remain independent. Unsetting a string offset throws `NotSupportedException`. Use `CharAt` and `Length` for Unicode character operations rather than byte offsets.

`IsBlank` uses PHP's ASCII trim characters, so a nonbreaking space is not blank. `Exactly` compares bytes against another Stringable, a string or a byte array; other values do not compare equal.

## Splitting into collections

`Explode(delimiter, limit)` splits literal bytes and returns a Collection of strings. A positive limit caps the number of parts, keeping the unsplit remainder in the last part. Zero behaves as one. A negative limit removes that many trailing parts, including the only part when the delimiter is absent. An empty delimiter throws `ArgumentException`.

`Split(length)` chunks valid UTF-8 by Unicode scalar count. Chunk lengths must be between 1 and `int.MaxValue`, matching mbstring's range; invalid lengths throw `ArgumentOutOfRangeException`. The `long` argument lets callers receive that error for out-of-range PHP-sized integers. A string pattern that passes PHP's integer filter also selects chunking and ignores regex limits and flags; `"2"` is a chunk length, while `"02"` is an invalid regex pattern.

`Split(pattern, limit, flags)` otherwise uses a PHP-delimited PCRE pattern. Zero and minus one mean unlimited splitting. Other negative limits behave as one. `StringSplitFlags.NoEmpty` suppresses empty pieces, `DelimiterCapture` includes matched capture groups, and `OffsetCapture` returns `StringSplitSegment` values with `Value` and byte `Offset` properties. Capture groups do not consume the part limit; unmatched intermediate captures have offset minus one, and trailing unmatched groups are omitted. Invalid patterns or engine matching errors return an empty Collection. Unknown flag bits are ignored.

```csharp
var words = Str.Of("Foo Bar Baz").Explode(" ", 2); // Foo, Bar Baz
var chunks = Str.Of("é😀x").Split(2); // é😀, x
var pieces = Str.Of("é,x").Split("/(,)/", flags:
    StringSplitFlags.DelimiterCapture | StringSplitFlags.OffsetCapture);
// StringSplitSegment values: (é, 0), (,, 2), (x, 3)
```

Text results decode strict UTF-8. Use `ExplodeUtf8(byteDelimiter, limit)`, `ChunkUtf8(length)` or `SplitUtf8(pattern, limit, flags)` when pieces may contain malformed UTF-8. The first two return lists of independent byte arrays; regex splitting returns `ByteStringSplitSegment` values with byte arrays and byte offsets, whether or not OffsetCapture is set. Numeric patterns still chunk in `SplitUtf8`. Raw chunking preserves mbstring's leading-byte-width behavior for malformed sequences. None of these operations mutates the source.

The shared regex compiler explicitly selects PHP's line-feed newline convention across operating systems; inline PCRE newline directives still override it.

Splitting follows PHP's UTF-check flags as well as its matching loop: `/u` validates the subject and advances empty matches by UTF-8 characters. An inline `(*UTF)` directive without `/u` retains PHP's unchecked, byte-wise advancement. Use `/u` when the pattern enables UTF mode and subject bytes need validation. This runtime adaptation retains the [PHP license and acknowledgment](../LICENSE.php.md).

## Scalar conversions

`ToInteger(int base = 10)` returns a signed 64-bit `long`. Base 10 accepts a leading numeric prefix, including decimal fractions and exponents, then truncates toward zero. Other bases accept digits through base 36 and stop at the first invalid byte. Base 0 detects hexadecimal (`0x`), binary (`0b`) and leading-zero octal forms; explicit bases 2 and 16 also accept their prefixes. Integer overflow saturates to the 64-bit bounds. Invalid bases return zero, matching PHP. A decimal numeric prefix that parses as an infinite floating-point value converts to zero.

`ToFloat()` returns a `double` from the leading numeric prefix. It preserves negative zero, subnormal values and floating-point overflow to infinity. Nonnumeric input converts to zero. Both numeric conversions operate on the stored bytes and do not require valid UTF-8.

`ToBoolean()` accepts the case-insensitive ASCII tokens `1`, `true`, `on` and `yes`, with optional surrounding spaces, tabs, carriage returns, line feeds or vertical tabs. Other values return false; form feeds and null bytes are not ignored. This follows PHP's boolean filter rather than general PHP truthiness. Conversions leave the stored bytes unchanged.

```csharp
long decimalValue = Str.Of("1.9e2 trailing").ToInteger(); // 190
long hexValue = Str.Of("0xff").ToInteger(0); // 255
double fraction = Str.Of(".6 tail").ToFloat(); // 0.6
bool enabled = Str.Of(" YeS ").ToBoolean(); // true
```

## JSON and extensions

The default System.Text.Json converter writes a JSON string, including when the value is nested in arrays or objects. `ToJson()` and `JsonSerialize()` also expose the string value. Malformed UTF-8 cannot be serialized as JSON. Deserialization accepts JSON strings; null follows the serializer's reference-type handling.

Stringable supports the existing [conditional](conditionable.md), [tap](tappable.md) and [macro](macros.md) APIs. Its macro registry is independent of `Str` and the collection hosts. Invoke a registered macro explicitly with `InvokeMacro`.

The string-specific conditionals are `WhenContains`, `WhenContainsAll`, `WhenEmpty`, `WhenNotEmpty`, `WhenStartsWith`, `WhenDoesntStartWith`, `WhenEndsWith`, `WhenDoesntEndWith`, `WhenExactly`, `WhenNotExactly`, `WhenIs`, `WhenIsAscii`, `WhenIsUuid`, `WhenIsUlid` and `WhenTest`. They accept a callback and optional fallback, each receiving the original Stringable and the boolean predicate result. A null return preserves the receiver. The fluent variants return Stringable; the corresponding `…Result` methods preserve arbitrary callback results, including false, zero and empty arrays. Only the selected callback runs, and callback exceptions propagate.

```csharp
var title = Str.Of("tony stark")
    .WhenEndsWith("ark", (text, matched) => text.Title())
    .Append("!");
var selected = Str.Of("foo").WhenExactlyResult("foo", (text, matched) => 0);
var piped = Str.Of("foo").Pipe(text => text.Upper().Append("!"));
```

`Pipe` always creates a new Stringable from its callback result, with the same scalar conversion and subclass factory behavior as other transformations. `Test` and `IsMatch` accept PHP-delimited PCRE patterns or an iterable of patterns, stop at the first match and dispose the iterator. They match the original bytes, so `/u` validates UTF-8 while byte patterns can match malformed text. They use the same PCRE2 parser as native regex validation, including PHP modifiers and engine limits. Invalid patterns and matching errors return false; PHP diagnostics are not emitted as CLR warnings. `Match` returns a new facade containing the selected match, and `MatchAll` returns a Collection; see [regex extraction](string-regex.md) for capture selection, partial results and raw-byte APIs.

Subclasses can override `protected virtual Stringable New(ReadOnlySpan<byte> bytes)` to preserve their type through fluent transformations. The default factory creates a base Stringable. Converter attributes are not inherited by System.Text.Json: direct serialization of a derived static type requires registering `new StringableJsonConverter()` in `JsonSerializerOptions.Converters`, or annotating the derived class. `ToJson()` already serializes through the base type. Deserializing a derived type requires its own converter.

## ASCII conversion

`Ascii(language)` returns a new facade using language-specific mappings and the upstream transliteration fallback. See [ASCII conversion](string-ascii.md) for raw-byte APIs and locale behavior.

## Transliteration

`Transliterate(unknown, strict)` supports table-based and ICU transforms, null/raw fallbacks and owned fluent results. See [transliteration](string-transliteration.md) for native dependencies and replacement-cache behavior.

## Slugs

`Slug(separator, language, dictionary)` applies language-aware ASCII conversion, ordered dictionary replacements and Unicode filtering. See [slug generation](string-slugs.md) for raw separators, replacement templates and trim behavior.

## Scanning

`Scan` parses formatted fields into a Collection; `ScanUtf8` preserves raw captures. See [string scanning](string-scanning.md) for conversions, partial results, widths and numbered destinations.

## HTML values

`ToHtmlString()` returns a Laravel HTML value that implements ASP.NET Core `IHtmlContent`. `StripTags` removes tags while retaining bytes and supports allowed-tag strings or name lists. See [HTML values](string-html.md) for rendering, nullable values, raw bytes and attribute behavior.

## Markdown

`Markdown` and `InlineMarkdown` render HTML through new fluent instances. See [Markdown rendering](string-markdown.md) for configuration, extensions and strict encoding.

## Hashing

`Hash(algorithm)` returns lowercase hexadecimal digest text in a new facade and accepts raw input bytes. See [string hashing](string-hashing.md) for all 60 supported algorithms and reference coverage.

## Dumping

`Dump` inspects the receiver and additional values through a configurable handler and returns the same instance. See [fluent dumping](string-dumping.md) for labels, execution-flow isolation, raw bytes and CLR console rendering.

## Encryption

`Encrypt` and `Decrypt` use an explicit encrypter or the current execution scope. Both preserve raw bytes and subclass factories, and default to raw string mode. See [encryption](encryption.md) for key rotation, serialization and ASP.NET Core integration.

## URI conversion

`ToUri()` returns a `UriValue` parsed from the receiver's bytes. See [URI values](uri-values.md) for component, origin, encoding, immutability and JSON/HTML contracts.

## Date conversion

`ToDate(format: null, timezone: null)` creates an immutable `DateTimeOffset` from the receiver's bytes. It shares PHP format handling, relative expressions, clock configuration and pinned timezone history with query dates. See [date values](date-values.md) for behavior and CLR limits. The separate `date-values` suite replays the complete original `testToDate` and `testToDateThrowsException` methods.

## Reference coverage and generation

The `stringable` fixture replays 140 complete methods from the pinned Laravel `SupportStringableTest.php`, recording actual calls, byte results and object identity. Callback traces record which delegate ran, its input values, nested string operations and return value. Additional scenarios cover scalar construction and concatenation, byte offsets, independent copies, resolved conditions and null/falsy callback results. Scalar conversion matrices cover bases, integer boundaries, floating-point bit patterns and every possible byte. Floating-point traces preserve the IEEE 754 bits, including signed zero and infinities. The `stringable-splitting` suite adds literal/chunk/regex matrices for limits, capture flags, zero-length matches, offsets, invalid patterns and every possible leading byte. CLR integration tests cover JSON, subclass factories, macros, fluent conditionals, callback failures and iterator disposal.

Run `python tools/generate-stringable.py` to regenerate the typed forwarding methods and PHP observation inventory; `--check` verifies both without editing. The local PR completion gate runs this deterministic check. Regenerate or verify reference traces with `./tools/fixtures.ps1 -Suite stringable [-Check]` using the pinned reference runtime.

Date operations remain to be ported. The fixture's declared-method inventory preserves the upstream surface for subsequent work.
