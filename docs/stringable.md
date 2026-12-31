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

`Pipe` always creates a new Stringable from its callback result, with the same scalar conversion and subclass factory behavior as other transformations. `Test` and `IsMatch` accept PHP-delimited PCRE patterns or an iterable of patterns, stop at the first match and dispose the iterator. They match the original bytes, so `/u` validates UTF-8 while byte patterns can match malformed text. They use the same PCRE2 parser as native regex validation, including PHP modifiers and engine limits. Invalid patterns and matching errors return false; PHP diagnostics are not emitted as CLR warnings.

Subclasses can override `protected virtual Stringable New(ReadOnlySpan<byte> bytes)` to preserve their type through fluent transformations. The default factory creates a base Stringable. Converter attributes are not inherited by System.Text.Json: direct serialization of a derived static type requires registering `new StringableJsonConverter()` in `JsonSerializerOptions.Converters`, or annotating the derived class. `ToJson()` already serializes through the base type. Deserializing a derived type requires its own converter.

## Reference coverage and generation

The `stringable` fixture replays 116 complete methods from the pinned Laravel `SupportStringableTest.php`, recording actual calls, byte results and object identity. Callback traces record which delegate ran, its input values, nested string operations and return value. Additional scenarios cover scalar construction and concatenation, byte offsets, independent copies, resolved conditions and null/falsy callback results. CLR integration tests cover JSON, subclass factories, macros, fluent conditionals, callback failures and iterator disposal.

Run `python tools/generate-stringable.py` to regenerate the typed forwarding methods and PHP observation inventory; `--check` verifies both without editing. The local PR completion gate runs this deterministic check. Regenerate or verify reference traces with `./tools/fixtures.ps1 -Suite stringable [-Check]` using the pinned reference runtime.

Additional conversions, HTML/URI/date operations, transliteration, Markdown and cipher helpers remain to be ported. The fixture's declared-method inventory preserves the upstream surface for subsequent work.
