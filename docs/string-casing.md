# String helpers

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

## Containment

```csharp
Str.Contains("Taylor Otwell", new[] { "missing", "Otwell" }); // true
Str.ContainsAll("Taylor Otwell", new[] { "taylor", "otwell" }, ignoreCase: true); // true
Str.DoesntContain("Taylor", "missing"); // true
```

`Contains` accepts one string or an iterable of strings and returns true when any nonempty needle matches. `ContainsAll` requires a nonempty iterable and succeeds only when every needle matches. Empty strings never match, and an empty iterable returns false for both methods. `DoesntContain` negates `Contains`.

Arrays, dictionaries (values), collections and lazy iterables are supported. Enumeration stops at the first decisive result and disposes the enumerator. A null haystack returns false for containment; `Contains` does not enumerate its needles in that case. `ContainsAll` still visits its first needle before returning false, matching Laravel. Null scalar needles mean an empty needle set for `Contains`; `ContainsAll` rejects null or scalar needle inputs.

Case-insensitive matching lowercases the complete haystack and each needle with pinned mbstring behavior, then compares ordinally. This preserves PHP's contextual casing behavior; it does not equate every pair of Unicode case-fold variants. `tools/fixtures.ps1 -Suite string-containment [-Check]` replays all three original methods and their data providers, then checks null/empty, Unicode and generator cases.

## Word initials and capitalization

`Str.Initials(value, capitalize: false)` takes the first Unicode scalar of each whitespace-delimited word. Set `capitalize: true` to uppercase the resulting initials with the pinned Unicode mappings. Uppercasing can expand a single initial, so `Initials("ßeta ﬃrst", true)` returns `SSFFI`.

`Str.Ucwords(value, separators: " \t\r\n\f\v")` uppercases lowercase letters at the beginning of the string or immediately following a separator scalar. It preserves the remaining text and separator characters. Unlike `Ucfirst`, it uses full uppercasing, so `Ucwords("ßeta")` returns `SSeta`. It only transforms characters in PCRE's pinned lowercase-letter category. Custom separator matches follow Laravel's non-overlapping pattern behavior, including separators that are themselves lowercase letters.

Empty input returns an empty string. Null inputs throw `ArgumentNullException`; null or empty Ucwords separators are rejected. The `string-word-initials` fixture replays both original Laravel methods and a multilingual/custom-separator matrix. The Unicode digest additionally checks Ucwords with default and overlapping separators across every valid Unicode scalar.

## APA titles

`Str.Apa(value)` follows Laravel's APA-style title transformation. It lowercases words, then uppercases their first scalar while preserving Laravel's English/French minor-word list, hyphen handling and punctuation boundaries:

```csharp
Str.Apa("back to the future"); // "Back to the Future"
Str.Apa("first: the end");     // "First: The End"
Str.Apa("self-report");        // "Self-Report"
```

Minor words of at most three scalars remain lowercase unless they start a non-hyphenated title word at the beginning or after `.`, `!`, `?`, `:`, `—` or `,`. Hyphen-separated parts use the same minor-word list independently. Initial capitalization uses full Unicode uppercasing, so expansions remain possible. Unicode whitespace between words collapses to one ASCII space.

Strings containing only PHP's default trim characters (`space`, tab, newline, carriage return, vertical tab and NUL) are returned unchanged. Other whitespace-only strings, such as a nonbreaking space, produce an empty result. Null input throws `ArgumentNullException`. The `string-apa` fixture replays the complete original Laravel method and adds punctuation, minor-word, hyphen, Unicode and blank-input cases.

## Titles and headlines

`Str.Title(value)` applies mbstring's Unicode word-title casing to the complete string. It titlecases word starts, lowercases subsequent cased characters, preserves case-ignorable characters inside words and handles contextual final sigma. Punctuation, digits and whitespace follow the pinned mbstring word-state rules. It preserves the input's separators and spacing.

`Str.Headline(value)` formats identifiers or text for display:

```csharp
Str.Title("jefFErson coSTella"); // "Jefferson Costella"
Str.Headline("fooBar_baz");     // "Foo Bar Baz"
Str.Headline("laravel_php");    // "Laravel Php"
```

With multiple whitespace-delimited words, Headline titlecases those words. With a single word, it first splits at Unicode uppercase letters using `UcSplit`. It then replaces hyphens and underscores with spaces and removes empty and literal `"0"` segments, matching Laravel's array-filter behavior. Empty input returns an empty string; null input throws `ArgumentNullException`.

The `string-titles` fixture replays both original Laravel methods, including the long title case, then adds Unicode, punctuation, sigma and zero-segment cases. The shared Unicode digest checks title casing in three contexts and uppercase splitting across every scalar. `UcSplit` uses the pinned PCRE uppercase-letter category.

## Replacement and removal

`Str.Replace(search, replacement, subject, caseSensitive: true)` and `Str.Remove(search, subject, caseSensitive: true)` accept scalar strings or iterable inputs:

```csharp
Str.Replace(new[] { "?1", "?2" }, new[] { "first", "second" }, "?1 ?2");
Str.Remove(new[] { "o", "a" }, "Foobar"); // "Fbr"
Str.Replace("ž", "X", "Žltý", caseSensitive: false); // "Xltý"
```

Search terms run sequentially, so a later term can replace text produced by an earlier term. A scalar replacement is reused for every term. A replacement iterable pairs with search terms by position; missing replacements mean empty strings. A scalar search with an iterable replacement throws `ArgumentException`. Empty search terms are ignored.

Scalar subjects return strings. Iterable subjects return a string array for sequential numeric keys or a dictionary for named keys. Collection and traversable inputs are materialized once before replacement. Replacement values are literal text, including dollar signs and backslashes.

Case-insensitive ASCII searches use PHP's ASCII-only matching and do not equate `s` with `ſ`. Non-ASCII searches in valid text use the pinned PCRE Unicode simple-case equivalences. Full case expansions such as `ß` versus `ss` are not matched. Any invalid UTF-16 string in a batch selects the ASCII fallback while preserving its original code units.

`Str.ReplaceUtf8(searchBytes, replacementBytes, subjectBytes, caseSensitive)` handles scalar raw UTF-8 inputs and returns bytes. Valid case-insensitive inputs use the same Unicode behavior as the string API. If any input is malformed UTF-8, matching falls back to PHP's ASCII rules and preserves the raw bytes. Case-sensitive replacement is byte-oriented. This overload ports the original malformed-UTF-8 test without converting it to replacement characters.

`tools/fixtures.ps1 -Suite string-replacement [-Check]` replays all original Replace/Remove methods, including invalid argument and raw byte cases, then checks scalar/array combinations and Unicode equivalences.

## Deduplication

`Str.Deduplicate(value, characters: " ")` reduces runs of spaces by default. Supply a scalar string or an `IEnumerable<string>` to apply other terms sequentially:

```csharp
Str.Deduplicate("foo   bar");              // "foo bar"
Str.Deduplicate("a😀😀😀b", "😀");          // "a😀b"
Str.Deduplicate(" laravell  ", new[] { " ", "l" }); // " laravel "
```

The method preserves Laravel's regex behavior: a multi-scalar term supplies a literal prefix followed by repetitions of its final scalar. For example, `Deduplicate("abbb", "ab")` returns `ab`, while `abab` stays unchanged. Terms are also PHP replacement strings: `$0` refers to the complete match, and references to absent captures such as `$1` become empty text.

An empty term list leaves the input unchanged. Null input or terms, empty scalar terms and malformed Unicode in an executed scalar operation are rejected with argument exceptions. The `string-deduplication` fixture replays the complete upstream method and adds Unicode, multi-scalar, replacement-reference and term-order cases.

## Substring replacement

`Str.SubstrReplace(value, replacement, offset: 0, length: null)` works in Unicode scalars:

```csharp
Str.SubstrReplace("A😀Б", "!", 1, 1); // "A!Б"
Str.SubstrReplace("1200", ":", 2, 0); // "12:00"
Str.SubstrReplace("1234", "567", 2, -1); // "125674"
```

Zero length inserts text. A missing length removes the remaining suffix. Negative offsets and lengths preserve Laravel's composition of multibyte substring operations: the prefix comes from the original value, while length selects the remaining tail relative to the suffix at the offset.

For iterable subjects, replacement, offset and length arrays pair by position rather than key. Missing replacement entries mean empty strings; missing offsets mean zero; missing lengths mean removal through the end. Subject keys are preserved, with sequential numeric keys returning a string array and named keys returning a dictionary. A scalar replacement, offset or length is reused for each subject. For a scalar subject, a replacement array supplies only its first entry, or an empty string when empty. Offset or length arrays with a scalar subject throw `ArgumentException`.

Offsets and lengths use .NET integer values, including negative limits. Null subjects are rejected. The `string-substring-replacement` fixture replays all five original methods and exports a scalar/array/Unicode matrix. CLR tests also cover collection subjects and extreme integer offsets.

## Base64

`Str.ToBase64(value)` accepts either a .NET string (encoded as UTF-8) or a byte span. `Str.FromBase64(value, strict: false)` accepts encoded text or a byte span and returns decoded `byte[]`:

```csharp
Str.ToBase64("foo");                   // "Zm9v"
Str.ToBase64(new byte[] { 0, 255 });    // "AP8="
Str.FromBase64("Zg", strict: true);     // byte[] { 0x66 }
Str.FromBase64("A", strict: true);      // null
```

Decoding returns bytes so arbitrary PHP byte strings round-trip without text replacement. Apply an explicit text decoder when the decoded content is known to use a particular encoding. Null string inputs throw `ArgumentNullException`.

Permissive decoding skips unknown characters, whitespace and padding anywhere, matching PHP. Strict decoding rejects invalid characters, data after padding, incomplete one-digit groups and incorrect padding lengths. It accepts unpadded input with valid lengths and skips only ASCII space, tab, CR and LF. Empty successful input produces an empty byte array; strict failures produce null, adapting PHP's `false` result to a nullable byte array.

The `string-base64` fixture replays both original Laravel methods, checks all 256 byte values in three input positions under both modes, and adds padding, whitespace, Unicode and binary round-trip cases.

## Width limits

`Str.Limit(value, limit: 100, end: "...", preserveWords: false)` limits the prefix using pinned mbstring width units. Wide characters consume two units; other Unicode scalars consume one, including combining marks. The appended marker does not consume the prefix budget:

```csharp
Str.Limit("这是一段中文", 6); // "这是一..."
Str.Limit("The PHP framework for web artisans.", 10, preserveWords: true); // "The PHP..."
Str.Limit("abc", -1); // "ab..."
```

If the original input fits, it is returned unchanged, including whitespace and markup. Otherwise, default truncation trims PHP's trailing ASCII trim characters from the prefix before appending the marker. A null marker behaves like an empty string.

Word-preserving truncation removes markup with PHP-compatible quote, comment and processing-instruction handling, collapses CR/LF runs, trims PHP's default ASCII trim characters and avoids the final partial word when possible. It preserves Laravel's distinction between width-based clipping and scalar-based boundary checks. HTML entities remain encoded.

Negative limits subtract from the effective input width. A negative limit exceeding that width throws `ArgumentOutOfRangeException`; for word preservation, cleanup can reduce the effective width. Null input throws `ArgumentNullException`.

`unicode-width` records widths observed from the pinned PHP runtime. A digest test verifies every valid Unicode scalar through the public Limit API. The `string-limit` fixture replays the complete upstream method, exports width/marker/word-preservation combinations and checks 1,712 deterministic markup cases, including malformed and quoted input.

## Phrase excerpts

`Str.Excerpt(text, phrase: "", radius: 100, omission: "...")` returns context around the first matching literal phrase:

```csharp
Str.Excerpt("This is a beautiful morning", "beautiful", radius: 5);
// "...is a beautiful morn..."
Str.Excerpt("prefix[/]suffix", "[/]", radius: 0); // "...[/]..."
```

Matching uses pinned PCRE Unicode case equivalences and retains the original matched text. The phrase is literal, so regex punctuation has no special meaning. Radius counts Unicode scalars on each side, independently of display width. Each clipped side receives the omission marker when it differs from the trimmed full context.

Null text and phrases behave like empty strings. A null omission marker selects the default `...`. No match returns null. The method retains markup; callers can provide plain text when they want markup excluded. Negative radii preserve Laravel's substring behavior: prefix context is omitted and suffix context excludes that many trailing scalars.

The implementation preserves the reference expression's newline behavior: prefix and suffix cannot span interior LF characters, but the phrase itself can. A final LF outside the phrase is excluded from captured context. Initial context uses PHP's ASCII edge trimming, while clipped sides use Laravel's Unicode/invisible-character trimming.

`string-excerpts` replays the complete original method and adds phrase/radius/marker combinations over Unicode, whitespace, null, newline and literal-punctuation inputs. The .NET API exposes typed radius and omission parameters in place of PHP's options array.

## Word wrapping

`Str.WordWrap(value, characters: 75, lineBreak: "\n", cutLongWords: false)` wraps at ASCII spaces and leaves long words intact unless cutting is enabled:

```csharp
Str.WordWrap("Hello World", 3, "<br />"); // "Hello<br />World"
Str.WordWrap("😀😀😀😀", 2, cutLongWords: true); // "😀😀\n😀😀"
```

Unicode text counts one unit per scalar rather than UTF-8 byte. Break strings are inserted literally, including Unicode and control characters. Tabs are not word separators. Existing break handling follows Laravel's separate ASCII and Unicode paths; the Unicode path wraps an intermediate scalar skeleton before inserting the requested break string. This preserves behavior with embedded LF, NUL and literal U+001A characters.

For nonempty input, an empty break or cutting at width zero throws `ArgumentException`. Non-cutting zero widths and negative widths retain PHP's behavior. Empty input returns an empty string before these combination checks. Null input or break strings throw `ArgumentNullException`.

`string-word-wrap` replays the complete original method and exports width/break/cutting combinations, repeated control-character runs and deterministic mixed ASCII/Unicode sequences. The API uses the C# parameter name `lineBreak` for PHP's `$break` argument.

## Counted labels

`Str.Counted(value, count)` pluralizes a word and prepends its formatted count:

```csharp
Str.Counted("order", 1);    // "1 order"
Str.Counted("order", 1000); // "1,000 orders"
Str.Counted("child", new[] { "a", "b", "c" }); // "3 children"
```

It uses the existing English inflector and invariant thousands separators, matching `Plural(..., prependCount: true)`. Negative one uses the singular form. The sequence overload uses available count metadata without enumeration; otherwise it consumes the sequence once to calculate its count. Null sequences throw `ArgumentNullException`.

`string-counted` replays the complete original method and adds negative/zero counts, irregular and uncountable nouns, empty labels, arrays and collections. CLR tests check metadata-only and deferred sequences.

## Word counts

`Str.WordCount(value, characters: null)` follows PHP's byte-based counting under the pinned runtime's C character locale:

```csharp
Str.WordCount("Hello, world!");       // 2
Str.WordCount("a1b2c", "0..9");       // 1
Str.WordCount("мама");               // 0
Str.WordCount("мама", "абвгдеёжзийклмнопрстуфхцчшщъыьэюя"); // 1
```

ASCII letters are word characters by default. Apostrophes and hyphens can join words, with PHP's special handling for the first apostrophe/hyphen and the final hyphen. Additional characters form a byte mask, including increasing `a..z` ranges. String inputs and character lists are encoded as UTF-8 first, so custom multibyte alphabets retain PHP's byte-mask behavior rather than becoming Unicode scalar ranges.

The byte-span overload accepts arbitrary input bytes and an optional raw character mask. Classification is invariant across .NET cultures and operating systems. This makes the locale choice explicit: Laravel delegates to a PHP function whose default results can vary with the process character locale.

Null string inputs throw `ArgumentNullException`. Malformed character ranges throw `ArgumentException`, adapting PHP's range warning to a CLR argument error. Empty input returns zero before validating ranges, matching the reference.

`string-word-count` replays the full original method with C character classification and exports all 256 byte values under default, single-byte and full-range masks, plus punctuation, multibyte alphabets and malformed ranges.

## Trimming

`Str.Trim`, `Str.Ltrim` and `Str.Rtrim` remove both, leading or trailing edges respectively. Their default character set includes Laravel's Unicode whitespace and invisible characters:

```csharp
Str.Trim("\u200b foo \ufeff"); // "foo"
Str.Ltrim(" foo ");           // "foo "
Str.Trim("abc123abc", "a..z"); // "123"
Str.Trim(" foo ", "");        // " foo "
```

A null character list selects the Unicode default. An explicit character list uses PHP's UTF-8 byte mask and increasing ranges; an empty list leaves the input unchanged. Invalid ranges throw `ArgumentException`. Null string inputs throw `ArgumentNullException`.

`TrimUtf8`, `LtrimUtf8` and `RtrimUtf8` accept byte spans and return bytes. Their one-argument forms use Unicode defaults when the input is valid UTF-8, falling back to PHP's ASCII trim set for malformed input. Their two-argument forms always use the supplied raw byte mask, including masks that cut through a multibyte sequence.

The string APIs decode custom-mask results as strict UTF-8. If a byte mask produces malformed output, they throw `DecoderFallbackException`; use the byte overloads to preserve that output. Default trimming of malformed UTF-16 similarly falls back to ASCII edges while retaining the original code units.

`string-trimming` replays all four original methods, including malformed UTF-8 and long interior whitespace runs. It checks every byte value with default/custom masks and verifies all three string defaults across every valid Unicode scalar. Excerpts share the same Unicode edge-trimming helper.

## Case conversion modes

`Str.ConvertCase(value, mode: StringCaseMode.Fold)` supports all eight full/simple modes:

| Mode | Behavior |
| --- | --- |
| `Upper`, `Lower`, `Title` | Full Unicode mappings, including expansions and contextual lower/title casing |
| `Fold` | Full case folding for comparison text; this is the default |
| `UpperSimple`, `LowerSimple`, `TitleSimple`, `FoldSimple` | Single-scalar mappings without expansions; simple lower/title do not apply final-sigma context |

```csharp
Str.ConvertCase("Straße");                            // "strasse"
Str.ConvertCase("Straße", StringCaseMode.Upper);       // "STRASSE"
Str.ConvertCase("Straße", StringCaseMode.UpperSimple); // "STRAßE"
```

The enum values match PHP's `MB_CASE_*` constants. Unknown values throw `ArgumentOutOfRangeException`; null string input throws `ArgumentNullException`. The string overload operates on Unicode text and is independent of .NET culture.

The byte-span overload accepts `mode` and an optional .NET `Encoding`. It decodes, converts and re-encodes using that encoding, honoring its configured encoder/decoder fallbacks. The default is UTF-8 with `?` substitution, matching the pinned mbstring default. ISO-8859-9 (code page 28599) applies PHP's encoding-specific Turkish dotted/dotless-I mappings. Pass a .NET encoding object for other character encodings; callers retain control of codec providers and fallback policy.

`string-convert-case` replays the original Laravel method and checks nine encodings, all Latin-1/ISO-8859-9 byte values, malformed UTF-8 and mode validation. The shared Unicode digest checks all eight modes in isolated and word contexts for every valid scalar. Existing Lower/Upper/Title helpers use the same full mappings.
