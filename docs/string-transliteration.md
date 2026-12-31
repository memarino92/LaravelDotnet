# Transliteration

`Str.Transliterate(string? value, string? unknown = "?", bool strict = false)` converts Unicode text using Laravel's portable-ascii rules. Null input becomes an empty string. `Stringable.Transliterate` returns a new facade through the subclass factory.

```csharp
Str.Transliterate("ⓣⓔⓢⓣ@ⓛⓐⓡⓐⓥⓔⓛ.ⓒⓞⓜ"); // "test@laravel.com"
Str.Of("🎂🚧🏆").Transliterate("H").Value(); // "HHH"
Str.Transliterate("中文", strict: true); // "zhong wen"
```

The default mode uses the pinned portable-ascii 2.1.2 transliteration banks. Unknown characters become the fallback string; null fallback retains unknown characters and empty table entries, while an empty fallback removes unknown characters. Table entries marked `[?]` are treated as unknown. Input cleaning normalizes whitespace and Word punctuation, removes malformed UTF-8 and strips invisible control bytes according to the upstream rules. Pure ASCII follows the upstream fast path, including its treatment of tabs, newlines and control bytes `0x10` and `0x13`.

Strict mode first applies the exact ICU transform `NFKC; [:Nonspacing Mark:] Remove; NFKC; Any-Latin; Latin-ASCII;`, then uses the table-based fallback for remaining characters. The pinned native backend is ICU 77.1, matching the reference PHP runtime. It handles context across characters and scripts. Native transforms synchronize access to the shared compiled transform, grow output buffers when required and release temporary unmanaged buffers after each call.

The framework references Icu4C.Runtime platform packages 77.1.6 for Windows x64/ARM64, Linux glibc and musl x64/ARM64, and macOS x64/ARM64. Their build targets are excluded; they supply native assets without changing the application's .NET globalization configuration. Default transliteration does not load ICU. Strict transformations load and check the packaged version; missing native assets or native initialization errors throw rather than silently selecting another ICU version. The full local gate exercises Windows x64 and an isolated NuGet consumer; other listed RIDs have package-asset checks, not execution tests on this machine.

`Str.TransliterateUtf8(ReadOnlySpan<byte> input, bool strict = false)` returns owned bytes with the default `?` fallback. The overload accepting `byte[]? unknown` supports arbitrary fallback bytes or null. Fluent `Stringable.Transliterate(ReadOnlySpan<byte> unknown, bool strict = false)` preserves raw fallback bytes through its factory. String inputs and fallback strings require valid UTF-16. String results use strict UTF-8 decoding; use the byte APIs or `ToBytes()` when a raw fallback produces malformed text.

Portable-ascii caches replacement maps, and their warm behavior is observable with non-ASCII fallbacks. For example, repeated calls replacing an unknown character with `ü` can return `ü` first and `u` later. The port preserves ordered replacement behavior within the current logical execution flow. Maps live in `AsyncLocal` state so independent request/task flows do not share their replacement history; child flows inherit an existing context in the usual .NET way. Cache updates are synchronized.

The `string-transliteration` fixture replays three complete original static Laravel test methods, including every special-character provider row, and records 21,991 ordered calls. Additional cases cover every transliteration bank, strict and default modes, null/empty/custom fallbacks, all byte values, long expanding output, context-sensitive scripts, seeded mixtures and warm non-ASCII/raw fallbacks. Ordered replay is intentional because replacement caches affect later calls. The main `stringable` fixture replays the complete original facade `testTransliterate`. CLR tests cover strict UTF-16 boundaries, raw results, subclass factories, output-buffer growth, concurrent native transforms and execution-flow isolation.

Regenerate observations with `./tools/fixtures.ps1 -Suite string-transliteration -Php <pinned-php>`; append `-Check` to verify deterministic output. The exporter requires PHP 8.4.29 with ICU 77.1 and validates the installed portable-ascii source hashes.

See the [portable-ascii license](../LICENSE.portable-ascii.md) and [ICU runtime notices](../LICENSE.icu-runtime.md). The runtime packages carry Apache-2.0 packaging terms, Unicode-3.0 native ICU terms and the Windows VC++ runtime notices.
