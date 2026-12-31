# String scanning

`Stringable.Scan(string format)` returns a `Collection` of fields parsed from the original bytes. It follows Laravel's `scan`, backed by PHP's `sscanf` rules:

```csharp
var serial = Str.Of("SN/123456").Scan("SN/%d"); // [123456L]
var name = Str.Of("Otwell, Taylor").Scan("%[^,],%s"); // ["Otwell", "Taylor"]
var reordered = Str.Of("12 word").Scan("%2$d %1$s"); // ["word", 12L]
```

Supported conversions are `d`, `D`, `i`, `o`, `x`, `X`, `u`, `f`, `e`, `E`, `g`, `s`, `c`, `n` and bracket sets. `%%` matches a literal percent. Fields support assignment suppression (`%*d`), byte widths (`%3s`), one ignored size modifier (`h`, `l`, `L`) and numbered destinations (`%2$d`). Numbered and sequential fields cannot mix; repeated destinations, indices outside 1–255, malformed sets and unknown conversions throw `ArgumentException` before consuming input. Gaps in numbered destinations remain null.

Integer fields produce `long`, with signed overflow saturated. Unsigned values above `long.MaxValue` produce decimal strings; unsigned overflow saturates at `ulong.MaxValue`. `%i` recognizes octal and hexadecimal prefixes. Floating fields produce `double`, retaining signed zero and overflow to infinity. Numeric fields consume at most 63 bytes, even without a width. An incomplete exponent is left for subsequent fields.

`%n` stores the consumed byte count without reading input. Format whitespace consumes any number of ASCII whitespace bytes. String fields stop at whitespace; PHP's `%c` also stops at whitespace, although it does not skip leading whitespace and defaults to width one. Bracket sets support inversion, leading literal `]`/`-` and reversed ranges; ranges compare signed bytes as in the pinned PHP runtime. Embedded NUL terminates input and format.

Unmatched fields remain null. Input exhaustion before any conversion returns an empty collection; literal or conversion mismatches otherwise retain the allocated field slots and any completed results. Suppressed conversions and `%n` count as completed conversions for input exhaustion.

`ScanUtf8(ReadOnlySpan<byte> format)` returns an `IReadOnlyList<object?>` with the same numeric/null values and owned `byte[]` fields, including unsigned decimal strings. This preserves partial UTF-8 characters and malformed bytes. `Scan` strictly decodes returned strings and throws `DecoderFallbackException` if a captured field is malformed UTF-8; suppressed fields do not need decoding. Both APIs leave the original facade unchanged.

The `stringable` fixture replays Laravel's complete original `testScan`. The separate `stringable-scan` fixture observes the pinned 64-bit PHP 8.4.29 runtime across conversions, widths, signed/unsigned boundaries, partial results, numbered fields, errors, all 256 byte values and seeded inputs. Floating expectations retain exact IEEE 754 bits. Regenerate with `./tools/fixtures.ps1 -Suite stringable-scan -Php <pinned-php>`; append `-Check` to verify determinism.

The adapted scanner retains the [PHP notice](../LICENSE.php.md) and [Tcl notice](../LICENSE.tcl.md).
