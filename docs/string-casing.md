# String casing

`Str.Lower`, `Str.Upper`, `Str.Lcfirst` and `Str.Ucfirst` use the pinned PHP mbstring behavior, independent of the current .NET culture and operating system:

```csharp
Str.Upper("Straße");   // "STRASSE"
Str.Lower("ΟΣ");       // "ος" (contextual final sigma)
Str.Ucfirst("ßeta");   // "Sseta" (title casing)
Str.Lcfirst("İTAIL");  // "i\u0307TAIL"
```

The first-character methods transform the first Unicode scalar and preserve the remaining string. First title casing can expand to several scalars; it differs from full uppercasing. Full lowercasing accounts for Greek final sigma and surrounding cased or case-ignorable characters. Empty strings stay empty. Null inputs throw `ArgumentNullException`.

The embedded tables record observed mappings from PHP 8.4.29. `tools/fixtures.ps1 -Suite unicode-casing [-Check]` regenerates or verifies them against the pinned mbstring data source. A digest test checks all four public operations and two sigma contexts for every valid Unicode scalar. The separate `string-casing` fixture replays the four original Laravel test methods and adds multilingual and contextual cases.
