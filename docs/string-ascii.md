# ASCII conversion

`Str.Ascii(string? value, string language = "en")` converts text using Laravel's language-aware ASCII rules. Null becomes an empty string. `Stringable.Ascii(language)` returns a new facade through its subclass factory.

```csharp
Str.Ascii("ä ö ü Ä Ö Ü", "de"); // "ae oe ue Ae Oe Ue"
Str.Ascii("х Х щ Щ ъ Ъ иа йо", "bg"); // "h H sht Sht a A ia yo"
Str.Of("ü").Ascii().Append("!").Value(); // "u!"
```

The implementation uses the pinned portable-ascii 2.1.2 language tables, with the common merged map followed by locale overrides. Locale normalization lowercases ASCII letters, replaces hyphens with underscores and collapses repeated language prefixes (`de-DE` becomes `de`; `de-AT` becomes `de_at`). Unsupported locales use portable-ascii's table-based transliteration fallback, retaining unknown characters until final ASCII filtering. This can produce different results from a supported locale.

Replacement uses the longest matching byte sequence and supports multi-character map keys. Short inputs retain the upstream library's filtering rules for combining characters. Whitespace normalization and Word punctuation conversion follow the upstream maps. CRLF, CR, LF and tabs become spaces; unsupported bytes and control characters are removed. The upstream implementation retains control bytes `0x10` and `0x13` in its final ASCII filter, and this port preserves that behavior. The unknown-locale fallback may remove them earlier during cleaning.

`Str.AsciiUtf8(ReadOnlySpan<byte> value, string language = "en")` accepts arbitrary bytes and returns an owned byte array. Malformed UTF-8 follows the pinned library's cleanup path: supported locales skip map replacement and remove unsupported bytes; unsupported locales remove malformed sequences before transliteration. String inputs require valid UTF-16; unpaired surrogates throw `EncoderFallbackException`.

The deterministic `ascii-data` exporter preserves all 51 language tables, the merged map and 189 transliteration banks, including sparse bank indices. Its 195 source files and license are hash-pinned in `tools/upstream.json`. The `string-ascii` matrix has 15,526 observed calls, covering every language-map key, all merged-map keys, all transliteration-bank code points, unknown and normalized locales, raw bytes and seeded combinations. The main `stringable` fixture also replays Laravel's complete `testAscii` and `testAsciiWithSpecificLocale`.

Regenerate data with `./tools/fixtures.ps1 -Suite ascii-data -Php <pinned-php>` and observations with `-Suite string-ascii`. Append `-Check` to compare output without modifying the repository. The observation exporter validates the installed portable-ascii source hashes against the same manifest.

Language and transliteration data retain the [portable-ascii MIT notice](../LICENSE.portable-ascii.md). The separate [transliteration API](string-transliteration.md) supports strict ICU transforms; `Ascii` follows Laravel's table-based fallback.
