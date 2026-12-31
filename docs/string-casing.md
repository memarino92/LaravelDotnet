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

## Naming conversions

```csharp
Str.Studly("laravel_php_framework");      // "LaravelPhpFramework"
Str.Pascal("ALL_CAPS", normalize: true); // "AllCaps"
Str.Camel("Laravel_php_framework");     // "laravelPhpFramework"
Str.Snake("LaravelPhpFramework");       // "laravel_php_framework"
Str.Kebab("LaravelPhpFramework");       // "laravel-php-framework"
```

`Studly` and its `Pascal` alias split hyphens, underscores and Unicode whitespace, then titlecase the first scalar of each word. Their optional `normalize` flag lowercases complete ASCII acronym words first. `Camel` lowercases the first scalar of the default Studly result. These operations preserve existing letter casing within each word.

`Snake` follows Laravel's ASCII capital boundaries, ASCII word capitalization and Unicode whitespace removal; it does not insert boundaries at every Unicode uppercase letter. Adjacent ASCII capitals each create a boundary, so `LaravelPHPFramework` becomes `laravel_p_h_p_framework`. `Kebab` uses the same conversion with a hyphen delimiter.

Custom Snake delimiters preserve PHP replacement-string behavior, including `$1`, `${1}`, `\1` and numeric text adjacent to the source capture reference. For example, a delimiter of `2` combines with PHP's `$1` prefix into a reference to nonexistent group 12, which removes the preceding character. Normal delimiters such as `_`, `__`, spaces and hyphens are inserted as expected. Null inputs or delimiters throw `ArgumentNullException`.

`tools/fixtures.ps1 -Suite string-naming [-Check]` replays the five original Laravel naming methods and a matrix of Unicode text, normalization flags and replacement delimiters. Repeated calls are independent; the .NET implementation does not retain an unbounded input cache.
