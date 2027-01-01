# Porting and reference tests

## Porting the next behavior

Work one observable contract at a time. Select a case from the pinned Laravel tests, express its inputs and expected result, implement the C# API, and exercise it from an application. Reuse data providers directly where possible. For tests that boot a PHP application, translate the scenario and assertions into a .NET integration test and record the upstream method it covers.

After pushing the feature branch and opening its pull request, run `./tools/complete-port-pr.ps1 -Number 123` with the GitHub CLI authenticated. The command runs locked restore, the full Release test suite, and package verification locally, rebase merges the tested commit, fast-forwards the checkout, and cleans up the merged branch. Rerunning it after a successful merge resumes cleanup. It preserves branch tips that have advanced since the merge.

The shared verification entry point is `./tools/test-port.ps1 -VerifyPackage`. Prepare the [pinned Redis runtime](redis-queue.md) and [pinned Beanstalkd runtime](beanstalkd-queue.md) once first. The runner owns standalone/three-primary Redis servers and a Beanstalkd server, caps the managed heap at 1 GiB, disables compiler/server reuse, validates completed TRX reports, and shuts down owned servers/build processes in `finally`. The completion script uses its default `Full` profile. The manually triggered workflow partitions coverage across Windows and native Linux Beanstalkd profiles, including their corresponding package checks. `./tools/test-redis-queue.ps1 -ReferenceCheck` selects Redis tests and checks the native Redis and Beanstalkd fixtures.

The local gate runs the full suite in two disjoint process partitions: the `LaravelDotnet.Tests.Support` namespace and everything else. This bounds report memory while executing every test once. Both partitions must produce completed TRX reports with executed tests and no failures or runner errors, including when the runner itself returns exit code zero. Theory rows are enumerated during execution to reduce discovery memory; every data row still runs. See the [xUnit configuration documentation](https://xunit.net/docs/configuration-files) for `preEnumerateTheories`.

The boolean/callback conditional validation builders are generated deterministically from `tools/generate-conditional-rule-builders.py`, using the Laravel commit in the upstream manifest for provenance. Run `python tools/generate-conditional-rule-builders.py` after changing their shared template; run it with `--check` to detect stale output. The local PR completion gate checks these files before restore, so Python 3 must be on PATH. This check runs offline and does not schedule or enable automatic CI.

The 24 parameterized conditional and field-list builders use `tools/generate-parameterized-rule-builders.py` with the same generation and `--check` workflow. The gate checks both generators. The `parameterized-rule-builders` fixture replays all 14 original Laravel builder-test methods and adds escaping, scalar-formatting and field-list matrices; regenerate and check it with `tools/fixtures.ps1 -Suite parameterized-rule-builders [-Check]` using the reference PHP runtime. The exporter checks the complete source method list so newly added methods cannot be silently omitted. The `current-password` fixture additionally replays the original authentication/hash dependency expectations and records guard selection and checker calls.

The same generator emits the 24 `Rule` factory methods in `Rule.Parameterized.cs`. Scalar factories and their original simple/strict-boolean tests use `tools/fixtures.ps1 -Suite scalar-rule-factories [-Check]`; its exporter preserves observed factory calls and fluent options before checking both validator pipelines against PHP.

`tools/fixtures.ps1 -Suite rule-factories [-Check]` exports the declared `Rule.php` method inventory, complete Contains/DoesntContain methods with inline providers, and public compilation maps/groups/callback traces. Tests compare the inventory to the public .NET factory methods so a newly declared upstream factory cannot be silently omitted.

The seven macro host APIs come from `tools/generate-macro-hosts.py`; generate after changing its template and use `--check` to detect stale output. The local completion gate runs this check. `tools/fixtures.ps1 -Suite macroable [-Check]` replays all original Macroable tests while observing the actual trait, including protected mixins, default arguments and the checked static-closure binding fallback. C# receiver scope uses the explicit `MacroContext` adapter documented in [macros](macros.md).

Stringable forwarding methods and the PHP observation inventory come from `tools/generate-stringable.py`. Generate after changing its definitions and use `--check` to verify deterministic output. The local completion gate checks this generator. The `stringable` fixture replays 140 complete original test methods plus callback, scalar-conversion and byte-offset scenarios; see [fluent strings](stringable.md) for the current scope and CLR adaptations.

The `stringable-splitting` fixture checks literal, chunk and regex splitting through the actual pinned facade, including every leading byte, capture/offset flags, empty matches, limits and diagnostic cases. Its exporter writes one compact case per line for review. Regenerate or check it with `tools/fixtures.ps1 -Suite stringable-splitting [-Check]`.

The `string-regex` fixture executes both original static Match and IsMatch methods, then adds capture-column, byte, modifier and partial-error matrices. Check it with `tools/fixtures.ps1 -Suite string-regex -Check`; the shared Stringable fixture also replays its complete Match method. See [regex extraction](string-regex.md) for API return types and nullable/raw-byte adaptations.

The `string-regex-replacement` fixture replays the original static replacement method and captures delegate arguments/results across template, limit, array and byte matrices. Regenerate or check it with `tools/fixtures.ps1 -Suite string-regex-replacement [-Check]`. Stringable also replays its full original replacement method through the shared callback observer.

Path fixtures use native Windows PHP observations and pinned Unix C routines compiled to WebAssembly. Generate/check `windows-path-letters`, then `stringable-paths`, with the pinned Windows PHP runtime, LLVM clang and Node.js. The manual workflow uses Windows for these observations; the checked-in .NET tests cover both styles on any host. See [path names](string-paths.md) for the exact contract and dependencies.

The `string-html` fixture executes all original HtmlString methods plus raw-byte, allowed-tag and deterministic malformed-markup cases. The tag parser is shared with word-preserving limits, so run both focused suites when changing it. Regenerate/check `string-html` and `stringable` with the pinned PHP runtime; see [HTML values](string-html.md).

## Verify the distributable package

String casing uses `unicode-casing` for the embedded runtime mappings and `string-casing` for the original Laravel methods and contextual examples. Both support `tools/fixtures.ps1 -Suite <name> -Check`; the Unicode exporter requires the pinned PHP/PCRE runtime. The full suite checks a reference digest over all four casing operations for every Unicode scalar.

`string-naming` replays the five original Studly, Pascal, Camel, Snake and Kebab test methods and adds normalization, whitespace and replacement-delimiter cases. Its exporter observes the actual pinned Str implementation while preserving the upstream assertions.

`string-containment` replays the three original containment methods with their complete providers and exports Unicode/null/empty/generator combinations. Additional CLR tests verify short-circuit enumeration and iterator disposal.

`string-word-initials` replays the original Initials and Ucwords methods. The shared `unicode-casing` fixture also pins PCRE's lowercase-letter categories and includes a Ucwords digest for every scalar with default and overlapping separators.

`string-apa` replays the full original APA title method and adds punctuation, minor-word, hyphenation and blank-input cases. It checks Laravel's observable transformation using the pinned Str implementation.

`string-titles` replays both original Title and Headline methods, including the original long-string assertion. The Unicode fixture also checks three title contexts and uppercase splitting for every scalar, with pinned PCRE uppercase-letter categories.

`string-replacement` replays complete Replace/Remove methods, encoding malformed scalar UTF-8 cases as base64. The CLR tests use the byte-oriented API for those rows and check collection/traversable materialization separately.

`string-deduplication` replays the original method and exports scalar/term-array combinations, including multibyte runs and PHP replacement references. Naming conversions share the replacement parser, so verify both focused suites when changing it.

`string-substring-replacement` replays all five original methods and exports combinations of subject shapes, replacement arrays, offsets and lengths. Original TypeError cases map to CLR argument exceptions; scalar offsets count Unicode code points.

`string-base64` replays both original methods and checks every byte value at three decoder positions in strict and permissive modes. Fixture inputs and decoded outputs use Base64 containers so malformed source bytes survive JSON export; strict failures use null in the .NET API.

`unicode-width` exports mbstring width ranges from the pinned PHP runtime. `string-limit` replays the complete original Limit method and exports negative/positive width combinations plus a deterministic markup-state matrix. It records the known negative-width PHP deprecation and rejects other diagnostics. The scalar digest verifies width behavior through the public .NET API.

`string-excerpts` replays the complete original method and exports phrase/radius/marker combinations, including null, Unicode, newlines and invisible edge characters. The CLR API uses typed radius and omission parameters; literal phrase matching follows the pinned PCRE case-equivalence data.

`string-word-wrap` replays the complete upstream method and checks break strings, cutting options, widths and mixed ASCII/Unicode/control-character sequences. The implementation preserves the Unicode skeleton and native NUL break-prefix behavior observed by the reference fixture.

`string-counted` replays the original Counted method and adds count/noun combinations. CLR tests also ensure collection count metadata avoids enumeration and deferred sequences are counted once.

`string-word-count` fixes the reference process character locale to C, replays the complete original method and checks all byte values with character masks/ranges. Inputs use Base64 containers to preserve raw bytes. Invalid-range warnings become explicit argument-error rows; other diagnostics fail the exporter.

`string-trimming` replays Trim/Ltrim/Rtrim and the complete long-interior-whitespace method. It exports raw-byte masks and malformed input as Base64, and records a digest of all three defaults across every valid Unicode scalar. Excerpt and Limit regressions cover their shared Unicode/ASCII edge helpers.

`string-convert-case` replays the complete original method, checks all eight mode constants and exports encoded byte conversions across nine codecs. The shared `unicode-casing` data also includes full folding and all simple mappings, with an eight-mode digest in isolated and word contexts for every scalar. Encoder/decoder fallback policy is explicit in the .NET byte API.

`tools/fixtures.ps1 -Suite tappable [-Check]` and `-Suite conditionable` replay the pinned shared-helper test methods. Conditionable also exports the callback truthiness and return-value matrix. The typed proxy adaptations and CLR callable constraints are documented in [Tappable](tappable.md) and [Conditionable](conditionable.md).

Run `./tools/test-port.ps1 -VerifyPackage` to build/test and pack the library with owned Redis and Beanstalkd servers. Package verification compares license notices, corresponding-source assets, README and NuGet metadata, then executes an isolated consumer, including fresh-process Redis and Beanstalkd delivery. `verify-package.ps1` can also run directly after a Release build when the caller supplies both owned server endpoints. The manual workflow uses the shared runner. The HTTP component reference is [Symfony HttpFoundation](https://github.com/symfony/http-foundation/tree/aa167b1b33fb3dc934a7a5f88228a448ee483c2f).

ULID generation behavior and its binary/base32 reference vector use [Symfony Uid v8.0.0](https://github.com/symfony/uid/tree/8395a2cc2ed49aa68f602c5c489f60ab853893df), pinned under `dependencies.uid` in the upstream manifest. Its 2020-present copyright notice is included alongside HttpFoundation's notice in the packaged [Symfony license](../LICENSE.symfony.md).

## Refresh reference cases

With PHP 8.2+ CLI, Python 3, PowerShell 7.3+, and network access, run either command from the repository root. Supply `-Php <executable>` or `-Python <executable>` when a runtime is outside your PATH. The URL, Unicode-case and timezone suites export pinned data with Python; the other suites use PHP.

```powershell
./tools/fixtures.ps1 -Check   # Compare against the checked-in JSON
./tools/fixtures.ps1          # Regenerate it
```

The [upstream manifest](../tools/upstream.json) pins the Laravel release, commit, and source hashes. Select one dataset with `-Suite <name>`.

| Suite | Reference behavior |
| --- | --- |
| `string-chop` | Imports Laravel's prefix and suffix removal providers |
| `route-uri` | Runs the Laravel URI provider against the upstream parser |
| `redirect-routes` | Imports the upstream redirect provider for HTTP tests |
| `numeric-validation` | Runs integer and numeric validation on the same JSON inputs exercised by .NET |
| `rate-limiter-keys` | Regenerates the PHP key translation table embedded in the framework |
| `content-negotiation` | Imports the HTTP request content preference provider |
| `typed-request-input` | Runs strict and loose request conversions against the pinned PHP trait |
| `url-protocols` | Exports the protocol allowlist embedded in the URL helper |
| `url-validation` | Imports Laravel's literal valid/invalid URL providers |
| `unicode-scripts` | Exports pinned Unicode 16 Scripts and Script_Extensions ranges |
| `email-spoof-validation` | Replays ICU script restriction results for all script/extension sets and combinations |
| `unicode-text-properties` | Exports pinned PHP mbstring/PCRE text/URL categories and ASCII case equivalents for all 1,112,064 scalars, with exhaustive fingerprints |
| `timezone-identifiers` | Exports identifier/current/country metadata from the pinned timelib database |
| `timezone-validation` | Imports all literal timezone cases from Laravel's validator tests |
| `file-validation` | Replays 70 assertions/exception expectations from all 23 file test methods plus 2,494 metadata/content/image/encoding/builder/application-rule cases, an image-builder exception and three rejected size suffixes using temporary Symfony files |
| `file-presence-validation` | Replays 27 validation/six message assertions from four original methods plus 443 native upload/presence/order cases; explicitly records the empty-path PHP file adaptation |
| `dependent-file-presence` | Replays 85 assertions/19 explicit messages from ten original methods plus 1,839 native dependency, guard, parameter and message cases |
| `value-file-presence` | 6,624 value-conditioned presence cases, including 84 original assertions from nine methods, 24 explicit messages and two count assertions |
| `consent-file-presence` | 736 accepted/declined presence cases, including 22 original assertions from four methods |
| `native-acceptance` | 3,162 consent field cases, including 62 original assertions and eight explicit messages from four methods |
| `native-scalar-validation` | 1,218 scalar, sizing and comparison cases, including 87 original assertions from seven methods |
| `native-comparisons` | All twelve original comparison/messaging methods: 73 validation assertions and 40 explicit message assertions, including mocked file sizes |
| `native-digits` | 358 native digit-count cases, including all 17 original assertions from testValidateDigits |
| `native-multiple-of` | 356 native multiple cases, including all 60 original provider rows and 60 message assertions |
| `native-arrays` | 257 collection-shape cases, including 13 original validation assertions and two messages from seven methods |
| `native-json` | 180 JSON metadata cases, including all six original assertions from testValidateJson |
| `native-text` | 546 text-rule cases, including 63 original assertions from thirteen methods |
| `native-identifiers` | 548 identifier/address/color cases, including 96 original assertions from nine methods and all three UUID providers |
| `native-urls` | 402 native URL cases, including all 255 original protocol/provider assertions |
| `dimensions-validation` | Replays six dimension-builder methods, 52 original raster/SVG assertions and the original dimension-message method, plus 312 constraint/presence cases and 5,573 PHP image-header observations |
| `native-dimensions` | 2,023 native dimension-object validation/conversion-error cases, 42 string observations and mutable parameter preparation traces |
| `native-can` | 4,275 native authorization cases using pinned Laravel Access Gate sources, including argument traces, guests, guards and class-message precedence |
| `array-builder` | 5,117 array-builder validation/conversion-error cases, 36 validated-output cases and 77 string observations |
| `array-key-builder` | 1,420 array-key validation/conversion-error cases, eight validated-output cases, 17 string observations and failed-rule parameter checks |
| `native-scalar-builders` | 3,152 numeric/string/date builder cases and 107 string observations with a frozen relative-date clock |
| `native-membership-builders` | 1,987 In/NotIn builder cases, 43 string observations and deferred parameter conversion traces |
| `avif-dimensions` | Records 11,960 prefix observations and 1,184 Laravel dimension/image checks across 80 owned AVIF samples and 512 deterministic mutations |
| `avifinfo-notices` | Reproduces libavifinfo BSD and AOM patent notices from the hash-pinned PHP 8.4.29 sources |
| `mime-extensions` | Imports all 1,848 preferred extensions from pinned Symfony Mime v8.2.3 |
| `libgnurx-source` | Packages hash-pinned corresponding source, licenses and Windows build instructions with deterministic ZIP metadata |
| `encoding-byte-validity` | Records byte-language membership for all 79 pinned encodings, including exhaustive one/two-byte and CJK/UTF-7/HZ units, plus 91 mode profiles and refined transitions |
| `encoding-validation` | Evaluates 639 byte samples through Laravel's file-content encoding rule for all 79 names, plus invalid-name exceptions and 370,600 independent stateful combinations |
| `password-validation` | Replays 130 assertions from 18 password test methods plus 96 presence/bail cases with an offline compromise verifier |
| `email-validation` | Replays pinned Laravel email syntax assertions and edge matrices |
| `fluent-email-validation` | Replays 330 cases from 25 fluent email methods, including added constraints; records one source/runtime disagreement explicitly |
| `native-fluent-email` | 5,966 native fluent-email cases, including 346 observations from all 27 original methods with offline DNS, additional native constraints and class-message boundaries |
| `email-dns-validation` | Runs pinned Egulias providers and offline DNS response matrices |
| `active-url-validation` | Replays Laravel fake-DNS assertions and URL host extraction cases |
| `date-validation` | Replays seven pinned Laravel date-test methods through the locked reference runtime |
| `english-inflection-rules` | Exports the English singularization and pluralization rules from Laravel's Doctrine Inflector dependency |
| `english-inflection-cases` | Imports the Doctrine English word-pair test provider |

When changing the Laravel pin, update the commit and hashes, regenerate the reference data, and review the diff. The [CI workflow](../.github/workflows/verify.yml) can be dispatched manually to check all datasets and run the Release tests. Automatic push and pull-request runs are paused while local verification is required by the merge script. Code and cases adapted from Laravel retain the [upstream license](../LICENSE.laravel.md).

The Unicode dependency uses a versioned upstream base URL and content hash. Its generated casing predicates carry [Unicode License V3](../LICENSE.unicode.md); the NuGet package identifies Unicode-3.0 in its composite license expression and package verification checks that notice alongside the other component notices. Content detection adds BSD libmagic and the LGPL libgnurx corresponding-source archive, as described in the [dependency notices](../LICENSE.libmagic.md). Framework source code remains MIT-licensed.

AVIF dimension parsing adapts libavifinfo bundled with the pinned PHP source commit. Its [BSD copyright/license and full Alliance for Open Media patent notice](../LICENSE.avifinfo.md) are generated from hash-checked inputs and verified in the package. The AVIF fixture evaluates fixed owned metadata/pixel samples through PHP 8.4.29 and locked Laravel; GD is only used when creating the checked-in sample bytes, not during regeneration or application validation.

Timezone validation embeds identifier metadata from [timelib 2026.03](https://github.com/derickr/timelib/tree/2032b729ae230a968f183328e2150724c7ff25dc), database version 2026.6. The exporter reads the generated PHP preamble's current-identifier flag and country bytes, plus abbreviation names and their first-listed offsets from `timezonemap.h` for date-format checks/comparisons; it does not embed timezone transitions or depend on the host timezone database. Source hashes and the dependency commit are pinned in the upstream manifest. The package includes and verifies the [timelib MIT notice](../LICENSE.timelib.md).

## Run the pinned validation reference

The reference tooling in `tools/reference-validation` uses Composer's lock file to pin the PHP dependency graph. All Illuminate components are fixed to Laravel 13.45.0. Identifier references also lock Symfony UID 8.0.0 and Ramsey UUID 4.10.0; their source commits are pinned in the upstream manifest and checked by the exporter. Use PHP 8.4.29, the pinned mbstring byte-validation reference, and install dependencies with `composer install --working-dir=tools/reference-validation --no-interaction --prefer-dist --no-scripts`. Vendor files stay ignored and are not part of the .NET package. PHP needs the extensions required by that lock file, including mbstring; file-content cases also require fileinfo. The manual workflow sets up PHP 8.4.29 with a SHA-pinned Node 24 action.

Then run `./tools/fixtures.ps1 -Suite date-validation -Check` (omit `-Check` to regenerate). `-Php` selects a PHP executable, and `-ReferenceAutoload` can select an existing reference installation's `vendor/autoload.php`. The manual verification workflow installs the locked reference before checking fixtures; automatic CI stays paused.

Encoding reference names and source provenance are pinned under `dependencies.mbstring`. Byte-validity data consists of observed membership facts; it does not embed PHP source or require PHP in the .NET application. Mode generation enumerates complete escape words, records each discovered mode's character language and final-state acceptance, and refines transition observations until equivalent modes agree. Unexpected mode counts or non-convergence fail the export. The independent fixture combines escape/data tokens without deriving its expected results from the transition model. The Laravel adapter supplies `File` instances with in-memory content so NUL/whitespace bytes are inspected rather than skipped as blank string fields. The exporters capture only the known deprecated transfer-encoding calls and empty-name `mb_strtolower(null)` case, verifying their counts. Other warnings and exceptions remain visible.

The exporter verifies the installed validation trait against the hash-checked pinned source, extracts seven named test methods, and runs their original assertions against Laravel. It freezes Carbon and built-in date/no-argument DateTime construction at 2018-01-01 UTC for repeatability. Its checked-in fixture records the 161 original assertions (141 JSON-representable cases and 20 native PHP DateTime cases), plus 593 additional date regressions evaluated by the same locked runtime. These include a deterministic 45-format/seven-instant matrix and adjacent numeric-field cases; the fixture contains 734 JSON cases in total. Native cases are marked explicitly for future typed-value APIs; serializing a DateTime object to a JSON string does not preserve its original validation behavior.

Email DNS and spoof fixture regeneration additionally require PHP `intl`; the DNS resolver is replaced with recorded responses, so regeneration never performs DNS requests.

Email spoof behavior is pinned to the script restriction algorithm in ICU 77.1 (Unicode 16.0.0). Reference matrices were generated with PHP 8.4.29 / ICU 77.1. When refreshing with a different ICU version, review any fixture changes against the pinned Unicode tables rather than silently changing the application policy. The distributable includes the ICU/Unicode notices.

ASCII maps and transliteration banks are generated by the `ascii-data` suite from hash-pinned portable-ascii sources. The `string-ascii` observation suite checks the installed reference package against those same hashes before recording outputs; see [ASCII conversion](string-ascii.md).

The `string-transliteration` observation suite requires PHP 8.4.29 with ICU 77.1 and replays calls in order, preserving replacement-cache effects. The .NET implementation uses pinned ICU platform-native assets and keeps replacement caches in the current execution flow; see [transliteration](string-transliteration.md).

The `string-slug` suite replays full original slug/null-conversion methods and captures native diagnostics for separator/trim edge cases. See [slug generation](string-slugs.md) for the raw APIs and character-mask adaptation.

Markdown observations use `string-markdown` and `markdown-commonmark`; embedded reference URL patterns use `markdown-url-patterns`. The specification fixture has separate CC BY-SA terms and must remain outside the framework package. See [Markdown](string-markdown.md) for API, configuration, extension and reference details.

The `string-hashing` suite covers all 60 algorithms exposed by the pinned PHP runtime, plus complete original facade hashing assertions. See [string hashing](string-hashing.md) for adapters, dependencies and byte semantics.

The `string-dumping` suite replays original dump-handler behavior against pinned Symfony VarDumper and checks ordered values/labels. The CLR renderer uses .NET diagnostic formatting; PHP casters/frontends remain separate porting work. See [fluent dumping](string-dumping.md).

The `encryption` suite replays every original Encrypter test and additional cross-cipher, serialization and payload-validation scenarios. Its deterministic entropy is confined to the reference-export process. Public CLR encryption uses `RandomNumberGenerator`; exact interoperability checks use recorded IVs through an internal test seam. See [encryption](encryption.md).

The `uri-values` suite replays complete original URI value methods and component matrices. `uri-schemes` generates the embedded port/type/origin table from the pinned League URI enum. `uri-query` checks unmangled query extraction with byte keys/values; `uri-query-interactions` runs original URI/query data contracts, conditional callbacks and additional query access/mutation matrices. `uri-query-identifiers` adds complete original UUID/ULID/enum contracts and byte/numeric coercion matrices. All use pinned source observations. See [URI values](uri-values.md) for current scope, raw APIs and source notices.

`uri-hooks` observes original macro behavior and URI dumps/redirect responses through the pinned HTTP reference packages. URI macro wrappers are generated with the other hosts by `tools/generate-macro-hosts.py`; add common API changes to the generator. The .NET URI response uses ASP.NET Core `IResult` and the pinned Symfony redirect template/header conventions.

`uri-url-factories` runs the original special-URL method through its real custom generator and records generator calls, arguments and parsed URI results. Additional cases distinguish omitted and explicit null parameters, arrays and absolute flags. CLR scope/isolation checks cover the .NET resolver adapter.

`date-values` runs the complete original fluent/query date methods against hash-checked Carbon sources, with an explicit reference clock. It adds free-form/formatted creation, relative expressions, reset/trailing modifiers, byte/whitespace inputs, offsets, DST and historical/future cases. `date-timezones` generates the embedded transition table from the pinned PHP 8.4.29/tzdb 2026.6 runtime; it rejects a version mismatch. Named-zone results use this table rather than host OS history. See [date values](date-values.md).

`interval-values` replays the complete original URI interval method and observes direct Carbon interval creation. Its matrices cover every unit, fractions, negative components, ISO values, aliases, integer/float boundaries and all byte separators. The exporter checks both CarbonInterval and Unit source hashes. See [interval values](interval-values.md) for immutable CLR components and TimeSpan conversion.

`fluent-temporal` replays the complete upstream Fluent date/interval methods and native scalar/object matrices. It checks the pinned Carbon timestamp implementation in addition to interval/date sources, records expected PHP conversion/deprecation diagnostics, and freezes the clock for temporal comparisons.

`fluent-enums` records all original Fluent enum/list/conditional methods and checks native backing conversions independently of the permissive validation-rule enum adapter. Numeric string-backed members, nested null elements, malformed bytes and invalid numeric arguments are included.

`request-temporal` replays the complete original HTTP request date and interval methods with the shared temporal value matrix. Installed request/input trait sources are hash-checked alongside Carbon sources; integration tests exercise body/query precedence through the public request reader.

`request-enums` ports the complete original request enum/list/conditional methods and a native backing-value matrix. Conversion errors are checked independently of unmatched enum values. Public reader integration verifies lazy defaults, nested input, query/body precedence and updates.

`request-uri` replays the complete original HTTP full-URL methods and records immutable URI creation from the same requests. Its matrices include every byte, malformed brackets, binary names, query collisions, PHP array append boundaries and input limits. Symfony Request/HeaderUtils sources are pinned and hash-checked, and their MIT notice remains packaged.

`request-query-mutations` shares the original full-URL method replay and adds byte-preserving addition/removal matrices. Its raw PHP-style input parser and URI encoder retain binary names/values separately from normal full-URL normalization. Regenerate this fixture together with `request-uri` after changing the shared request URL exporter.

`request-fingerprints` replays both complete original HTTP fingerprint tests, including the expected exception object, and adds native route/domain/method/IP matrices. The reference runtime includes pinned Illuminate routing/pipeline and Symfony routing packages; existing dependency pins remain unchanged. Routing and request source hashes are checked before recording values.

`bus-dispatcher` replays all 11 original dispatcher tests through the real pinned Laravel dispatcher/container/pipeline. Recording queue and JMac expectation adapters verify the original fake/mock assertions. Additional cases exercise resolver selection, direct/sync dispatch, pipeline short-circuits, inherited option overrides and bulk grouping collisions. Illuminate bus is pinned in the reference Composer lock with existing dependency versions unchanged.

`sync-queue` runs all nine original synchronous queue methods through the pinned queue/job/event code. Installed implementation hashes are verified; volatile duration values become float markers while original float assertions run. Additional native cases exercise releases/deletions/manual failure, callback/listener errors and after-commit precedence. CLR integration checks managed graph capture, async completion and ambient transaction outcomes. New reference Composer packages are pinned with existing package entries unchanged.

`queue-routing-options` runs all 18 original route/attribute methods with operation recording. Bulk registrations normalize PHP queue-name/pair values into typed CLR records; enum constants work in real C# attributes. The attribute matrix preserves JSON float types, including negative zero, and checks scalar coercion and invalid inputs.

`queue-interactions` executes all five original interaction methods with a narrowly scoped JMac failure matcher. Native sequences record full state and return identity before/after operations, including fake assertions. CLR adaptations for PHP null-exception/DateInterval assertion-message errors are explicit in the replay and API guide.

`queueable-options` runs all four original QueueableTest methods with every provider row. Hash-checked trait behavior is recorded after each fluent call, including callback results. Additional native sequences cover groups, delay reset, middleware wrapping and independent chain defaults; CLR checks verify captured delegate and list ownership.

`queued-job-middleware` runs the three original dispatch/middleware handler methods, with restoration and batch methods covered by the companion missing-model suites. Native sequences verify order, short-circuits and unique-lock release timing; a boundary adapter records release calls while the native handler makes the decisions. CLR integration checks async completion and mapped job context.

`queue-missing-models` runs all three original restoration delete/fail methods with exact job-mock expectations and the real Laravel event fake. Additional native values check payload truthiness and inherited attribute policy. CLR tests distinguish restoration failures from handler exceptions and verify live processed/failure event behavior. Database identifier serialization and hidden-context cleanup remain outstanding; the two batch methods are covered by `queue-missing-model-batches`.

`queue-control-middleware` runs every original method/provider/TestWith row for Skip, Release and FailOnException. Additional native cases verify eager factory callbacks and retained decisions across repeated calls. CLR tests cover asynchronous error filtering, exception identity, copied type lists, delay bounds and live synchronous state.

`queue-overlap-middleware` executes all seven original overlap methods through the native array cache and handler. Wrappers record external acquisitions and key generation without replacing lease logic. Expiry values freeze Carbon at a fractional month-end clock; CLR tests verify asynchronous ownership, replacement leases, runtime dates and service resolution after command capture.

`named-rate-limits` runs the complete original LimitTest and RateLimiterTest methods with all registration provider rows. Native matrices check weak fallback key coercion, shared-object duplicate mutation, unlimited/callback definitions and 64-bit decay. The RateLimiter macro wrapper is generated with the common macro hosts.

`queue-rate-limits` runs all fifteen original RateLimitedTest methods, validating every JMac cache expectation at the native boundary. Replays inspect both middleware and final queue job state, serialize/restore settings, and explicit subsecond clocks. The mocked missing-timer case preserves its original nonnegative-delay assertion; real-cache delays are compared exactly.

`queue-exception-throttling` executes all twelve original throttling methods against the real limiter, retaining reporting/backoff/key assertions. A reporter boundary records reports; anonymous-class key metadata uses stable identities without changing native decisions. Portable key cases and CLR tests cover precedence, async identity, terminal-rule order, capture and logging.

`batch-job-references` executes all four original BusBatchableTest methods, retaining assertions and recording lookup identity and fake state. Additional native cases cover fake lifecycle, status/options and updated counts. The CLR replay translates the original untyped repository sentinel into a typed Batch while checking reference identity.

`queue-batch-cancellation` executes the original SkipIfBatchCancelledTest with a narrow queue-job double that verifies its exact expectations, plus native stage cases. The CLR replay checks final job state and adds runtime lookup, capture, custom method and async/error tests.

`batch-repository` requires the pinned PHP PDO SQLite extension. It executes four original BusBatchTest inspection/cancellation/deletion methods and the native repository against SQLite for accounting, pagination, pruning, rollback and corrupt options. CLR tests also check durable reopening, two-connection counter changes, chunked pruning, savepoints and captured metadata. See [batch repositories](batch-repository.md).

`pending-batches` executes all 19 original BusPendingBatchTest methods, preserving assertions and narrow repository/batch mock expectations. An additional valid-job failure case verifies cleanup after bulk failure. `batch-dispatch` observes the native SQLite-backed batch for callback/event order and chain routing/edit snapshots; CLR integration tests cover sync execution, nested batches, async callbacks and reporting. See [pending batches](pending-batches.md) for managed callback storage limits.

`queue-missing-model-batches` executes the final two original CallQueuedHandlerTest methods with exact mock arguments/counts and adds native ID/UUID/registration/type matrices. CLR tests verify payload-only accounting, lazy resolution, missing rows and independent failure/restoration identity through the live sync driver.

Durable named callback tests reuse the eight native `batch-dispatch` function-callback sequences with the default PHP codec. File-backed application-reopen tests check scoped handler resolution; graph tests verify that ordinary PHP serialization bytes, aliases, cycles and binary/property keys remain unchanged. `batch-job-references` additionally observes keyed fake job arrays. See [named callbacks](named-batch-callbacks.md).

`batch-json` observes native throwing JSON encoding of batch metadata, preserving empty-object versus empty-array identity in fixtures. It covers callbacks, UTF-8, dates, fake state and invalid values; CLR tests check named keys, capture omission, cycle/depth errors and hosting configuration.

`batch-lifecycle` executes 18 original BusBatchTest methods with the real SQLite repository, pending batch and queue fake. The queue double validates every expected argument and call. CLR replay preserves assertions and compares queued graphs, stored rows and callback counters; serialized PHP chain comparisons use managed snapshot equality. The native fixture records the pending-chain facade smoke test and two PostgreSQL methods as remaining work rather than skipping them silently.

`pending-chains` runs nine original JobChainingTest configuration methods and 36 native dispatch observations using the real builder and dispatcher. Queue submission is the recording boundary; All 34 worker/integration methods additionally execute in worker-chains with the real database queue and daemon. CLR tests execute synchronous chains, dynamic edits, failure/release stopping, constructor behavior, recursive preparation and nested batches. See [pending chains](pending-chains.md).

`unique-job-locks` observes native UniqueLock acquisition/release against ArrayStore with a controlled clock. CLR replay covers duplicate, expiry and owner sequences; additional tests check attribute precedence and sync queue integration. See [unique job locks](unique-job-locks.md).

`pending-dispatch` preserves all 16 original configuration tests. `debounce-locks` observes 12 native owner/expiry/max-wait sequences with a controlled clock. See [pending dispatch](pending-dispatch.md) for lifecycle adaptations and context boundaries.

`queued-model-identifiers` executes all 23 original ModelSerializationTest methods, ten native identity observations and three SQLite restoration observations. No methods remain in that test-class inventory. See [queued model identifiers](queued-model-identifiers.md) for CLR adaptations and remaining parity.

`queued-pivot-identifiers` executes all four original EloquentPivotSerializationTest methods plus nine native edge observations. CLR replay preserves their assertions and checks composite/morph identity and database-order pivot collections. See [queued pivot identifiers](queued-pivot-identifiers.md).

`failed-job-providers` executes 25 original SQLite-backed provider tests with their assertions. One Stringable-ID double case remains explicitly inventoried; CLR database tests cover non-integer IDs, reopening, chunked pruning and failure events. See [failed-job storage](failed-jobs.md).
`database-queue-inspection` runs all twenty-eight unchanged original database queue integration methods and all provider rows, producing thirty cases with no remaining methods in that class. CLR replay covers their assertions, single-insert bulk behavior, object option precedence, batch ID, delays, after-commit insertion and reservation failure policy. Additional tests exercise competing connections, nested/ambient transactions, owner cleanup, release rollback, retry expiry, submission events, fresh-codec restoration, registered closure execution and legacy marker compatibility. The packaged consumer executes a persisted command in a separate process and verifies deferred insertion. Broader queue/worker tests remain further work. See [database queue](database-queue.md) and [durable command schemas](durable-queue-commands.md).

`queue-manager` runs all eight original QueueManagerTest methods. Native identity assertions run before service-provider normalization; the payload-hook result is replayed through a real stored payload. Seven additional production QueueManager/Dispatcher observations cover lifecycle registrations, response preservation, event identity and looping veto without connection resolution. CLR daemon tests exercise success and failure through the manager hooks, and the package consumer verifies before/after delivery. Additional CLR tests cover connection caching, scoped defaults, resolution errors, duration boundaries, registration order, custom bus resolvers, multiple database factories, failure listener deduplication and persisted unique-owner cleanup. See [queue connections](queue-connections.md).

`queue-routing-options` also replays registrations through the manager's Route/Forward facade. `database-queue-forwarding` adds seven pinned production SQLite observations for queue resolution, storage/inspection, reserve/release/clear, chained lookup boundaries and mutable after-commit routes. These are additional observations, not new upstream test methods. CLR tests exercise bus dispatch through forwarded database storage and worker execution; the package consumer checks routing and forwarding across processes. See [queue connections](queue-connections.md).

`sqs-queue` executes all 62 unchanged QueueSqsQueueTest methods with production SqsQueue/SqsJob and the AWS PHP SDK's MockHandler. Native SDK expectations check exact commands/parameters and are exhausted; configured container/cache/transaction boundaries verify arguments and call counts. CLR replay uses the AWS .NET SDK HTTP pipeline, with one isolated SDK boundary preserving the original malformed unknown-success-ID response. Additional checks cover scoped worker delivery, callback codec compatibility, overflow cleanup and ambient rollback owner fencing. The package consumer exercises the public driver and verifies its pinned Apache-2.0 SDK metadata. See [SQS queues](sqs-queues.md) and [AWS credential caching](aws-credential-cache.md).

`sqs-jobs` runs all ten original QueueSqsJobTest methods unchanged. Strict service boundaries verify handler/cache calls and native SDK expectations are exhausted; identity assertions run before job-marker normalization. Additional native observations cover inactive pointer values and ordinary-body reads. CLR tests retain handler identity, SDK receipt parameters and cache-isolation checks, including mutation after the first overflow read. Package verification exercises release, a second receive attempt and acknowledgment of its new receipt.

`aws-credential-cache` executes all 15 original QueueSqsConnectorTest methods unchanged with production connector/cache/lock classes and fake SDK credential providers. Native identity-key vectors supplement those methods. CLR tests cover expiration boundaries, concurrent refresh, fallback write-through, provider recovery, cancellation, distributed serialization and actual SDK signing. Array repositories and the memory distributed backend remain process-local; backend sharing/locking depends on the supplied store capabilities. See [AWS credential caching](aws-credential-cache.md).

`deferred-callbacks` records ten pinned production callback/collection observations, including mutable registrations, numeric name deduplication, nested draining and error boundaries. CLR replay adds awaited async callbacks; the isolated package consumer verifies scoped services and filtered nested work. `deferred-completion` executes both unchanged original HTTP integration methods through native routing, bus, sync queue, provider and middleware, with a minimal Testbench lifecycle/assertion adapter. Twelve supplemental production vectors cover response, job and command policies; CLR tests include real HTTP completion and worker execution. See [deferred callbacks](deferred-callbacks.md).

`deferred-queue` adds eight pinned production DeferredConnector/DeferredQueue observations using the same native host and actual database transaction manager. CLR replay verifies corresponding managed capture boundaries, mutations before execution/commit, inherited bulk/delay behavior, filtering and rollback. Additional integration checks cover the bus, nested deferred work and reporting failed jobs while continuing the drain. The package consumer executes a deferred command through public services.

`http-application-termination` records five native kernel/application lifecycle observations and five bus dispatch policy cases. Actual native termination methods run with constructor bootstrap side effects bypassed; sources are pinned and the real failing command must reach the exception reporter. CLR replay includes live HTTP completion and supplements it with logging fallback, awaited async commands, pending batches and fatal/generic callback failures. Package verification checks event/deferred/application order through the public termination API.

`queue-retries` runs all 32 original retry-command methods unchanged. Import adapters bypass application bootstrap and observe native command input/output; configured provider/queue/event doubles enforce original arguments and call counts. Native assertions run before duration/padding and inert serialized-state normalization. Lazy inputs are never enumerated by recording. CLR replay compares every case's provider/event/queue sequence and semantic output, with additional native range-selection vectors and database, SDK, encryption and cancellation integration. The package consumer requeues a real failed SQLite payload and executes it through the worker. See [failed-job retries](failed-job-retries.md).

`batch-retries` runs all three original batch-retry methods and seven production command policy observations. Repository/mutex boundaries remain strict and child command invocation is the explicit CLI boundary. CLR replay verifies native output/exit/call order, including the task renderer's boolean result convention. Integration covers owner-fenced one-hour cache leases across scopes, default-store switching, cancellation, exceptions and actual UUID failure requeueing through worker batch accounting. The package consumer repeats the persisted retry/delivery path. See [failed batch retries](failed-batch-retries.md).

`failed-job-maintenance` executes all four original forget-command methods and eleven production forget/flush/prune policies. Import adapters preserve production command behavior while bypassing application bootstrap and observing console output; provider boundaries and original assertions remain strict. CLR replay verifies IDs, cutoff instants, filtering, prohibition, messages and exit codes. SQLite/cancellation integration checks real deletion and retention without advancing another ID after cancellation. The package consumer verifies forgetting, protected flushing, pruning and queue-filtered flushing against UUID storage. See [failed-job maintenance](failed-job-maintenance.md).

`batch-pruning` runs both original pruning methods with their unchanged received-call assertions. Seven native policies supplement zero-hour cases with combined retention, capability selection, clock changes and exceptions. Original repository spies return zero for unconfigured calls and retain their NullOutput behavior; configured observations verify exact cutoffs/counts. CLR replay adds real SQLite boundary/overlap checks, cancellation and legacy explicit-interface compatibility. Package verification deletes old completed metadata after batch retry/delivery. See [batch-history pruning](batch-history-pruning.md).

`queue-pause-resume` runs all 17 original pause/resume test methods with native ArrayStore/Repository. A concrete single-repository Factory replaces only the test-double setup helper; original methods and the cross-slot regression execute unchanged. Six parser boundary observations and CLR store/lifetime/isolation checks supplement the replay. See [queue pausing](queue-pausing.md).

`queue-worker` runs all 41 original iteration/lifecycle/callback/interruption/timeout Worker tests with original native setup, worker and event/exception fakes. Foundation dependencies are pinned; original assertions and exception expectations execute before normalization. No methods remain in that class. On Windows, timeout tests use a deterministic signal-registration adapter and invoke the actual native callback; OS signal delivery is not covered. Signal notification tests use a narrow production-getter expectation adapter with verified call counts. CLR integration tests cover cancellation, active-command cleanup and asynchronous notification ordering. Its 81 lost-connection strings also drive deterministic C# generation checked by tools/complete-port-pr.ps1. Additional tests cover indexed polling, hook isolation/errors, database callbacks and bounded execution. The package consumer verifies hard termination in an isolated child process. See [queue worker](queue-worker.md).

`worker-chains` executes all 34 original JobChainingTest integration methods with a SQLite schema/application/CLI setup adapter and the actual Laravel queue, dispatcher and daemon. CLR replay covers durable command chains and named synchronous connections. Combined with the nine original builder methods in pending-chains, All 43 methods in that class are covered across the two suites. Named CLR catch callbacks replay the native closure case; async ordering, fresh-scope resolution, missing names, custom schemas and callback failures have additional coverage. The package consumer restores and advances a three-command chain in a fresh process, then persists batch continuation in one child and resumes it in another. See [durable chains](durable-queue-commands.md#durable-chains).

Queued-model restoration additionally replays native sparse numeric ID keys with a nonzero CLR array lower bound. Value-type arrays use collection restoration, preserving duplicate object identity and missing-row positions; empty arrays avoid connection resolution. The package consumer verifies an int[] identifier through the public API.

`file-failed-jobs` runs all 15 original filesystem-backed failed-provider tests and native boundary observations. UUID and time factories are deterministic; original equality assertions execute before exception normalization. Cache-lock failure observations use the actual native array cache with a write-failure boundary. CLR coverage includes cache coordination, extension-field preservation and shared failure listeners; the package consumer reopens and updates the file in a separate process. See [failed-job storage](failed-jobs.md).

`failed-provider-capabilities` observes the actual native null provider and reflects the current backend count/prune interfaces. CLR replay verifies matching capability exposure and confirms that disabled persistence preserves failure events and exception propagation. This is production-observation coverage, not a claim of original null-provider unit methods. See [failed-job storage](failed-jobs.md).

`dynamodb-failed-jobs` runs all five original DynamoDB failure-provider tests using pinned AWS PHP SDK 3.416.2 and its real MockHandler. UUID/Carbon factories and test-namespace time() provide deterministic boundaries. .NET replay sends requests through the actual AWS SDK to a local HTTP handler, validating serialization and response/error handling without cloud access. The package gate checks SDK versions/license metadata and public provider operations. See [DynamoDB failure storage](failed-jobs.md#dynamodb-storage).

The failed-job-providers fixture now also runs the original Stringable-ID method. Its narrow JMac adapters verify every configured call/argument and retain production conditional, ordering and resolver behavior. CLR replay executes real SQLite ordering and adapts one returned ID to Stringable at the reader boundary, then checks exact string/integer runtime types. All 26 original methods across the two database-provider classes are covered; combined with file/DynamoDB, all 46 original provider methods are replayed.

`failover-queues` runs both original FailoverQueueTest methods with strict manager/submission expectation adapters. Original assertions execute unchanged, and expectations verify argument types/counts and all configured invocations. Native failover, delay lookup and event dispatch remain production code. CLR coverage adds transition recovery, silent raw failures, first-connection SQLite reads, listener errors and scoped configuration; the package consumer exercises durable fallback and inspection. See [failover queues](failover-queues.md).

`encrypted-queue-commands` runs all four original JobEncryptionTest methods against real native SQLite with application/schema setup adapters. Production encryption, dispatch and queued handlers run. Original assertions and expected exception checks precede fixture recording. CLR tests replay the observations and exercise scoped restoration, managed sync execution, property selection and key rotation. The package consumer verifies encrypted restoration in a separate process with fresh registry and rotated key. See [encrypted queue commands](encrypted-queue-commands.md).

`queue-retry-windows` runs eight original job/attribute/listener methods in QueueRetryForAttributeTest unchanged against production native NullQueue, dispatcher and Carbon. The fixture inventories the two queued mail/notification wrapper methods still awaiting their subsystem ports. The pinned PHP mail/notification/broadcasting dependencies load their original declarations without stand-in classes; existing reference dependency versions are preserved. CLR and package checks cover fixed clocks, explicit deadlines and worker expiration. See [queue retry windows](queue-retry-windows.md).

`null-queue` observes production native NullConnector/NullQueue operations, with throwing capture/clone/execute and payload-hook sentinels. It is production-observation coverage rather than original null-queue unit methods. CLR replay includes real resource ownership and standard manager configuration; existing original retry-window cases now replay through NullQueue. Package checks cover discarded bus dispatch, raw/bulk operations, polling and deadline inspection. See [null queue transport](null-queue.md).

`queued-listeners` executes the unchanged optional integration method and 30 original QueuedEventsTest unit methods, including all nine uniqueness and five debounce cases. `queued-listener-callbacks` executes its remaining three original methods against production Dispatcher/QueueFake/SerializableClosure; together they cover all 33 methods in the pinned unit class. Production dispatcher/listener/unique/debounce/queue-fake/queued-handler behavior runs; strict boundary adapters validate arguments, predicates, exact call counts and ordered submissions. Original assertions precede CLR-name/owner normalization, with native names/keys retained. Native SerializableClosure observations map to managed delegates. The original listener RetryFor case also runs in queue-retry-windows, leaving its mail/notification wrappers pending. CLR checks add scoped durable delivery, async middleware/failure ordering, callback timing/state, lease release/fencing, custom stores, missing-model cleanup, rollback, old payloads and debounce delay/max-wait/eviction. The package consumer verifies fresh-process listener delivery, named callback state, replacement-owner protection and latest-owner delivery across scopes. See [queued event listeners](queued-event-listeners.md).
`failed-job-listing` runs all eight original listing methods and nine native projection policies. CLR replay checks structured rows, JSON, original text assertions and provider reads. Additional checks cover scoped registration, durable metadata without hydration and cancellation. See [failed-job listing](failed-job-listing.md).
`queue-clearing` runs all five original queue-clear methods with strict config/manager doubles and unchanged assertions, plus ten native policies. CLR replay verifies selected names, connection resolution, counts, messages, exit codes and partial failures. Real SQLite and package-consumer checks verify deletion of selected queues and retention of other jobs. See [queue clearing](queue-clearing.md).
`queue-restarts` executes both original restart integration methods unchanged through a Testbench command adapter and real native cache repository/store/facade. Five policies observe repeated timestamps, disabled existing signals and false/throwing writes. CLR replay, real SQLite daemon delivery, retention/cancellation checks and package verification cover the broadcaster and worker integration. See [queue restart signals](queue-restarts.md).


`queue-monitoring` records 21 native production observations because the pinned tree has no dedicated monitor command test. CLR replay checks ordered metrics/resolutions, nullable counts, JSON/text, thresholds and alerts. Real SQLite, cancellation, writer failures and unsupported transports supplement replay; the package consumer verifies real metrics and event delivery. See [queue monitoring](queue-monitoring.md).


`queue-processing-controls` observes 30 native pause/resume command cases with real manager, parser, cache and events. It supplements the existing 17 original manager tests rather than claiming upstream command methods. CLR replay verifies guards, parsing, signal changes and event-time state; daemon, shared-scope and cancellation checks cover delivery behavior. Package verification checks selected signals and global-resume isolation. See [queue pausing](queue-pausing.md).


`redis-queue` executes all 17 original queue/job unit methods and four metadata observations, and exports eight exact native Lua scripts. `redis-queue-integration` executes 34 original methods across 72 real-server cases using the original setup trait, real PhpRedis/Predis and unchanged assertions. CLR tests replay all 72 cases, canonicalizing numeric score strings only for inequality comparisons. Physical three-primary tests verify atomic operations, cross-primary enumeration, brace policies, bulk notifications and blocking/cancellation. Package checks restore encrypted commands in a fresh process and use a separate producer to wake a consumer proven blocked in BLPOP. The native fork method remains explicitly pending on Windows; the managed cross-process check covers its delivery scenario. See [Redis queue transport](redis-queue.md).

`beanstalkd-queue` captures all 11 original queue/job methods unchanged using actual Laravel/Pheanstalk 8.0.2 value classes and strict configured client boundaries, plus six native statistics/inspection/watch-list observations. CLR replay, framed TCP protocol tests, and real Beanstalkd 1.13 integration pass 30 tests. Package consumers verify encrypted restoration/acknowledgement across fresh processes and a separate producer waking a consumer proven blocked on the server. `tools/setup-beanstalkd-reference.ps1` builds the hash-pinned server on Linux or WSL Debian; the shared local runner owns its process and cleanup. The manual workflow splits Windows and Linux Beanstalkd profiles while PR completion retains the full local gate. See [Beanstalkd queue transport](beanstalkd-queue.md).

`queue-listener` captures all five original Listener methods unchanged, using genuine Laravel/Symfony process construction and strict configured run/memory/stop boundaries. Original command-line assertions execute before argument-vector/path canonicalization. CLR replay and the BCL process runner cover output forwarding, parent memory, argument snapshots, timeout/cancellation and owned child-tree cleanup. A small separately built process fixture supplies real child processes without runtime compilation. Package verification launches a fresh SQLite-backed one-job worker and checks restoration, acknowledgement, stream encoding and parent stopping. The manual `LinuxQueues` profile covers listener and Beanstalkd tests/package delivery; the default full PR gate remains unchanged. See [queue listener](queue-listener.md).

`queue-commit-policy` captures all five original BeforeCommitContract methods and 44 production Queue/SyncQueue decisions, preserving strict false-only marker overrides and native caller truthiness. One internal policy serves all five queue transports. CLR replay covers properties/fields and 200 actual transport submissions, with separate no-manager cases; package checks prove ambient transaction precedence and durable worker delivery. Beanstalkd server dependencies use an explicit test capability trait shared by the Windows/Linux verification profiles. See [queue commit policy](queue-commit-policy.md).

`queue-exceptions` captures both original exception factory methods unchanged and five native factory/subtype/family/job-identity observations. CLR factories preserve typed subtypes, timeout/max-attempts inheritance, exact job references and original constructor failures. Worker and package checks verify timeout/failure behavior; the complementary Linux queue profile also runs these cases. See [queue exceptions](queue-exceptions.md).

`database-queue-unit` captures all four original database unit methods unchanged, including genuine malformed-payload errors, payload-last record construction and cached MySQL lock selection with strict original connection/PDO boundaries. CLR replay covers generated JSON validation, shared record construction and cached reservation selection; remaining storage SQL is SQLite-specific. See [database queue unit-contract port status](database-queue-unit-contracts.md).

`worker-signals` captures twelve observations from the actual production signal-registration method and callbacks. CLR replay preserves state/event order and registration ownership. Isolated Linux package consumers verify real pause/resume, all three graceful shutdown signals on idle/active jobs, acknowledgement, prompt wakeup and restored native termination after disposal. See [worker process signals](worker-signals.md).

`queue-work-command` captures ten production option/dispatch observations, twenty SQLite modification-state observations and thirteen actual human-runtime formatter results. Separately, `tools/test-native-framework.ps1 -Suite queue-work-command` executes all nineteen original integration methods unchanged using a pinned full Laravel/Testbench/PHPUnit runtime, with 48 assertions and no failures, warnings or skips. Its method inventory and JUnit validation prevent partial execution from appearing successful. See [full native setup](../tools/reference-framework/README.md).

CLR command tests cover every original method, option mapping, scoped listener cleanup, connection-state tracking and formatting. Fresh NuGet consumers launch one-job/daemon commands in separate processes and check ordered restoration, naming, JSON fields, stop reasons, scoped resets and acknowledgement. Dedicated Unix command hosts explicitly own their signal registrations; applications own their console entry point/parser. See [queue work command](queue-work-command.md).

`console-parser` extracts all nineteen literal inputs from the original parser tests and captures full production argument/option models, plus twenty edge vectors. The separate full native suite executes all seven original methods unchanged (79 assertions). CLR replay compares every field/error and tests immutable independent snapshots and long input; package verification exercises the public definitions and defaults. See [console command signatures](console-command-signatures.md).
