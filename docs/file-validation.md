# Uploaded-file validation

`FileValidator` validates typed request maps containing ASP.NET Core `IFormFile` instances. It shares the framework's field traversal, wildcard expansion, message formatting and error envelope. Supported contracts include presence, file type, client extensions, content-based MIME/image types, raster dimensions, encoding and size.

```csharp
using LaravelDotnet.Http;
using LaravelDotnet.Routing;
using LaravelDotnet.Validation;

app.MapLaravelPost("/avatar", async (HttpContext context) =>
{
    var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
    var file = (IFormFile) input.File("avatar")!;
    return Results.Ok(new { file.FileName, file.Length });
}).WithFileValidation(new Dictionary<string, FileValidationRule>
{
    ["avatar"] = new FileValidationRule().Required().Types("png", "jpg").Extensions("png", "jpg").Max("2mb")
});
```

The endpoint filter parses the request and returns the ordinary `message`/`errors` JSON envelope with status 422 before invoking the handler on validation failure. Malformed form data returns 400. File streams remain available to the handler and belong to the active request. ASP.NET Core supplies multipart parsing and body limits. Metadata checks never open streams; MIME checks inspect content through a disposable read lease.

## Validate a typed map

Construct a validator from fluent policies or declarations:

```csharp
var validator = new FileValidator(new Dictionary<string, string>
{
    ["avatar"] = "required|file|extensions:png,jpg|max:2000",
    ["documents.*"] = "file|between:1,1024"
}, options =>
{
    options.Attributes["documents.*"] = "Document :position";
    options.Messages["max.file"] = ":attribute exceeds :max KB.";
});
var input = await request.ReadLaravelInputAsync(cancellationToken);
var errors = validator.Validate(input.AllInput());
```

Use `IReadOnlyDictionary<string, object[]>` when a parameter contains a pipe or when mixing declarations with supported rule builders or direct `JsonValidationRule` callbacks. Each string array entry is one complete rule, just as in Laravel rule arrays; pipe-separated bundles remain supported by the string-map and fluent APIs.

```csharp
var validator = new FileValidator(new Dictionary<string, object[]>
{
    ["choice"] = ["required", "in:red|blue,green"],
    ["code"] = ["required", new JsonValidationRule(context =>
    {
        if (context.NativeValue is not string code || !code.StartsWith("SKU-"))
            context.Fail("The code must start with SKU-.");
    })]
});
```

`WithFileValidation` accepts the same array map. Arrays are compiled at construction, so later changes to their entries do not change validation. Null arrays, null entries and unsupported entry types fail at construction. A string such as `"required|string"` inside an array is a single unsupported rule; supply separate entries instead.

File-policy objects compose directly with other declarations and alternatives:

```csharp
var text = new FileValidationRule().Types("text/plain").Extensions("txt").Max("2mb");
var validator = new FileValidator(new Dictionary<string, object[]>
{
    ["document"] = ["required", text],
    ["attachment"] = [new AnyOfValidationRule("integer").Or(text)]
});
```

A direct file-policy object is a nested rule, matching Laravel's `File`/`ImageFile` boundaries. It receives the complete typed input for dependent rules and callbacks, inherits native adapters and per-call database services, and retains upload ownership. Ordinary missing/blank/nullable guards skip the outer object. Declare `required` beside it to require a value; the .NET `Required()` convenience flag also enforces presence, and `Sometimes()` can suppress that requirement when absent. An additional `.Rules("required")` remains inside the nonimplicit policy and cannot require a missing outer field. Child exclusions preserve the outer validated value. The dictionary overload of `FileValidationRule` remains a convenience that expands its constraints into the outer field.

`ToJsonRule(options => ...)` snapshots a policy and child configuration for registration under an application rule name. Native registrations preserve original files and callback values; JSON registrations run the policy against converted JSON data, so nullable/additional checks still apply and JSON objects never impersonate uploads. Additional constraints are complete tokens, preserving pipes in regex patterns. Ordinary builder and database state snapshots; deferred native string-rule delegates retain their per-run behavior. Child error messages forward in order, with outer `file`/`image_file` aliases or the full CLR `FileValidationRule` name available for aggregate overrides. Literal-dot/star labels follow Laravel's restored-name lookup.

The `native-file-policy` fixture captures 70 validation observations while executing all 23 pinned `ValidationFileRuleTest` methods, plus native guards, image policies, callbacks, encoding, class overrides and wildcard/literal labels. It records 983 reference cases; representable non-file inputs also run through JSON registration. Fake upstream uploads retain their recorded MIME adapter, reported size and actual content. Standalone non-stringable objects and native dates rejected by PHP's encoding argument check map to `ArgumentException`; objects with an overridden `ToString()` use that text. The exporter checks the exact expected count of PHP's known null-encoding deprecation without hiding other diagnostics. Regenerate with `tools/fixtures.ps1 -Suite native-file-policy -Check` using the pinned runtime.

`Validate` returns a `MessageBag`; `ValidateOrThrow` raises `ValidationException` on failure. Rules and options snapshot at construction. Use `StopOnFirstFailure` to stop before the next field after a field fails. Wildcard groups and escaped literal keys such as `profile\.photo` follow the same conventions as JSON validation. A missing wildcard group produces no child matches; validate an explicit required file field when presence is required.

Supported declarations are `file`, `extensions`, `mimes`, `mimetypes`, `image`, `dimensions`, `encoding`, `min`, `max`, `size`, `between`, `required`, `present`, `filled`, `missing`, `prohibited`, `exclude`, `exclude_if`, `exclude_unless`, `exclude_with`, `exclude_without`, `boolean`, `array`, `list`, `array_keys`, `required_array_keys`, `in_array_keys`, `in`, `not_in`, `distinct`, `contains`, `doesnt_contain`, `in_array`, `same`, `different`, `confirmed`, `email`, `exists`, `unique`, `regex`, `not_regex`, `active_url`, `url`, `ip`, `ipv4`, `ipv6`, `mac_address`, `hex_color`, `uuid`, `ulid`, `json`, `ascii`, `alpha`, `alpha_num`, `alpha_dash`, `lowercase`, `uppercase`, `base64`, `starts_with`, `ends_with`, `doesnt_start_with`, `doesnt_end_with`, `timezone`, `date`, `date_format`, `date_equals`, `before`, `before_or_equal`, `after`, `after_or_equal`, `string`, `integer` (`int`), `numeric`, `decimal`, `multiple_of`, `digits`, `digits_between`, `min_digits`, `max_digits`, `gt`, `gte`, `lt`, `lte`, `accepted`, `declined`, `nullable`, `sometimes` and `bail`, plus the conditional rules below. Unknown declarations fail at construction. Optional missing/blank-string fields skip ordinary checks. `nullable` also skips null values; `required` rejects missing or empty values. A zero-byte `IFormFile` is present and can pass `file`/`required`; use a minimum to require content. Non-file scalar values fail `file` even when a client submits a filename as text.

## Select validated native values

`Validated(input)` validates once, throws `ValidationException` on failure, and returns only values addressed by the declarations. `Safe(input)` wraps the result in `ValidatedInput` with `Only`, `Except`, `Input` and typed access helpers. `Safe(input, keys)` selects named validated fields. These APIs retain upload and native object instances and copy collection containers so callers can edit the returned structure independently of the request map.

```csharp
var validator = new FileValidator(new Dictionary<string, object[]>
{
    ["profile"] = ["array"],
    ["profile.name"] = ["required", "string"],
    ["profile.photo"] = ["nullable", "file"]
});
var selected = validator.Safe(input.AllInput(), excludeUnvalidatedArrayKeys: true);
var name = selected.String("profile.name");
var photo = selected.Input("profile.photo") as IFormFile;
```

By default an addressed parent includes its full value, including children without individual rules, following Laravel's raw validator default. Set `excludeUnvalidatedArrayKeys: true` to select only addressed children beneath a parent with a literal `array` or `list` rule. An `array:name,photo` allowlist already validates the parent keys and retains that parent. Null parents remain present; optional missing values are omitted. Wildcard expansion preserves numeric keys and escaped literal keys. Native objects remain opaque beneath wildcard paths, so validation does not invent missing child fields inside an upload.

Each call is a fresh validation run; a single `Validated` or `Safe` call executes callbacks once. Stream ownership remains with the request, and extraction does not read or replace upload streams.

## Fluent email rule objects

Use `EmailValidationRule` directly in native declaration arrays or fluent file policies:

```csharp
var validator = new FileValidator(new Dictionary<string, object[]>
{
    ["contacts.*.address"] = ["required", new EmailValidationRule()
        .RfcCompliant().Rules("ends_with:@example.com", "same:approved")],
    ["photo"] = ["file"]
});
```

Each email object runs its underlying email declaration and additional complete rule tokens in a nested native validator. The child receives the full current input and the concrete attribute, retaining native values for application callbacks and using file metadata for size checks. Pipes inside an additional regex remain inside that token. The child inherits application rules, database rules and presence resolution, email strategies, content readers, labels and messages. Relative dates share the run's clock and timezone unless the child explicitly overrides them. Registered `ToJsonRule(...)` callbacks also bind to this native path; child configuration is captured once, including after callbacks and conditional rules. Builders are snapshotted when the validator or callback is created.

Child failures retain their rule names and messages. An outer class-rule message can replace the complete failure list, following Laravel's full-class, attribute-only and non-file short-alias lookup order. Use `typeof(EmailValidationRule).FullName` for full .NET class keys. Outer class replacers use that full class name; inner email replacers use `email`. Forwarded child messages are not expanded a second time. For protected literal-dot/asterisk attributes, Laravel's email wrapper performs an exact lookup of the restored attribute name before passing labels to the child; escaped or wildcard label entries can therefore fall back to the restored name. Explicit child label configuration retains its normal precedence.

Uploads remain opaque by default. To reproduce a trusted server-side file string, set `FileValidationOptions.EmailFileStringValue`; the callback receives the original `IFormFile`. The framework never substitutes a client filename. This matters for spoof-only mode, which checks scripts without requiring email syntax. The adapter also applies to raw native `email` declarations, and additional file checks retain the original upload and its bytes. DNS uses explicit application responses through `ValidateMxRecord(resolver)` or the inherited email DNS adapter; validation performs no implicit network lookup.

## Array-key rule objects

`ArrayKeysValidationRule` restricts the keys of a native array or map:

```csharp
var validator = new FileValidator(new Dictionary<string, object[]>
{
    ["profile"] = [new ArrayKeysValidationRule("name", "photo")],
    ["profile.photo"] = ["sometimes", "file"]
});
```

Fluent file policies accept it through `Rules(...)`. The constructor accepts keys, collections or `IArrayable` inputs, captures their containers and retains native leaf objects. Enum keys use backing values or configured string-name attributes. Stringable keys convert on `ToString()` or during per-attribute preparation before field validation; changed leaf text affects the next run. The comma-joined declaration remains one complete token, preserving pipes inside keys and Laravel's CSV behavior for commas and quotes. Empty collections render `array_keys:` with the source's empty-CSV parameter; a bare `array_keys` declaration without a colon raises `ArgumentException` when evaluated.

Messages support `:values` and `:unexpected` without reinterpreting placeholder-looking input keys. Replacers receive the parsed parameters, including null for an empty CSV field. The rule alone does not mark its parent for validated-output pruning; an accompanying plain `array` or `list` rule supplies that metadata. Accepted upload leaves retain their original objects and readable streams.

The pinned Laravel version exposes protected literal-dot/asterisk key names through `:unexpected`, including an opaque process-specific marker. The port preserves that behavior; reference fixtures normalize only the marker identifier. This same marker mechanism is shared with native guessed database columns.

## Dimension rule objects

Native declaration arrays and fluent file policies accept `DimensionsValidationRule` directly:

```csharp
var dimensions = new DimensionsValidationRule().MinWidth(640).RatioBetween(1, 2);
var validator = new FileValidator(new Dictionary<string, object[]>
{
    ["photos.*"] = ["required", "image", dimensions]
});
```

Dimension builders retain their ordered constraint values and convert them to text on `ToString()` or native rule preparation. Containers are copied when configured; retained stringable leaves render later. Each resolved attribute prepares one complete dimensions token before any field validation begins, including wildcard attributes. Commas use Laravel's CSV parser, while pipes inside a value remain part of that parameter. Prepared declarations stay fixed during the run; changed builder constraints or retained stringable values affect the next run.

`new FileValidationRule().Rules(dimensions)` uses this live object behavior. The existing `Dimensions(dimensions)` helper immediately renders and captures a string declaration instead. Binary floating-point parameters use PHP text formatting; .NET decimal parameters keep decimal precision. Arrays render as `Array`; enums, dates and non-stringable objects raise `InvalidOperationException` when conversion is attempted. Existing raster/SVG rules, message parameters and reader caching apply, and accepted uploads retain their original objects and readable bytes.

## Authorization rule objects

`CanValidationRule` works directly in native declaration arrays and fluent file policies:

```csharp
var validator = new FileValidator(new Dictionary<string, object[]>
{
    ["photo"] = ["required", "file", new CanValidationRule(gate, "select-photo")],
    ["company"] = [new CanValidationRule(gate, "select", typeof(Company), model)]
});
```

The Gate receives configured arguments followed by the original native subject. Models, dates, stringable objects and uploads retain their types and identity; authorization does not inspect object properties, stringify subjects or read upload streams. Configured argument containers are copied when the rule is created, while native leaves and the Gate remain live references. Each validation run resolves the Gate's current principal and policy state. Typed policies, guest permissions and before/after hooks follow the existing Gate behavior.

As in Laravel, PHP-falsey arguments are removed before authorization: null, false, numeric zero, `"0"`, empty strings and empty containers. The remaining arguments keep their order in the .NET list. The rule is nonimplicit and respects missing, blank, nullable, required and bail guards. Denial returns a validation error with status 422 in the HTTP filter; policy denial details are not included in its canonical message. `Safe` and `Validated` retain authorized native objects. Registered `ToJsonRule()` callbacks also receive native subjects when used with `FileValidator`.

Native authorization messages follow Laravel's class-rule lookup order: `attribute.<full rule class>`, `<full rule class>`, an attribute-only message, then `attribute.can` for fields whose declared type is not a file. Use `typeof(CanValidationRule).FullName` for the .NET class key, including wildcard attributes such as `photos.*.<full rule class>`. The short `attribute.can` alias is ignored for uploads unless numeric/array rules change the declared message type. Replacers use `can` and receive no parameters. JSON-only registration retains its existing canonical message behavior.

## Array rule objects

Use `ArrayValidationRule` directly in native declaration arrays to allow particular keys and constrain the number of items:

```csharp
var validator = new FileValidator(new Dictionary<string, object[]>
{
    ["profile"] = [new ArrayValidationRule("name", "photo").Between(1, 2)],
    ["profile.photo"] = ["sometimes", "file"],
    ["photos"] = [new ArrayValidationRule().Max(5)],
    ["photos.*"] = ["file"]
});
```

`Min`, `Max`, `Between` and `Exactly` constrain item counts. No keys means a plain `array` declaration; an allowlist emits `array:key1,key2`. Key collections and `IArrayable` inputs are captured by value at construction, retaining native leaf objects. Keys render when `ToString()` or validator construction expands the bundle; a constructed validator keeps its snapshot. Enum keys use backing values or configured string-name attributes. Duplicate key names remain, while identical constraints are removed in insertion order.

Keys use Laravel's comma-joined serialization, including CSV and pipe-splitting quirks. Plain array builders participate in validated-output pruning; key-restricted builders retain their allowed container according to Laravel's extraction rules. Original upload objects remain intact. Fluent file policies also accept the builder through `Rules(...)`. Size constraints on non-stringable objects raise `InvalidOperationException`, matching the reference's conversion error. Size messages choose declared numeric rules first, then declared array/list rules, then upload type.

## Fluent scalar rule objects

Native declaration arrays accept `NumericValidationRule`, `StringValidationRule` and `DateValidationRule` directly:

```csharp
var validator = new FileValidator(new Dictionary<string, object[]>
{
    ["count"] = ["required", new NumericValidationRule().Between(2, 10)],
    ["label"] = [new StringValidationRule().Min(2).Uppercase()],
    ["date"] = [new DateValidationRule("d/m/Y").After("start")],
    ["photo"] = ["file"]
});
```

Fluent file policies also accept these builders through `Rules(...)`. The validator snapshots each builder at construction and expands its pipe-separated declaration before computing numeric and date-format metadata. Later builder edits affect newly constructed validators. Numeric bounds therefore measure numeric input rather than text length, and date comparisons use the configured PHP date format for field references. Relative date helpers use the validator's clock for each run.

These builders follow Laravel's bundle parser: pipes inside a prefix, suffix or date argument introduce additional rules. Comma-joined affix arguments retain the existing CSV parsing behavior. Ordinary strings in native declaration arrays remain complete tokens. Binary floating-point numeric bounds use PHP's text precision and exponent spelling; .NET decimal bounds retain decimal precision. Existing rule guards, failure order, message parameters and native upload identity are preserved.

## Membership rule objects

Native declaration arrays and fluent file policies accept `InRule` and `NotInRule` directly:

```csharp
var validator = new FileValidator(new Dictionary<string, object[]>
{
    ["choice"] = [new InRule("red|blue", "green"), new NotInRule("green")],
    ["roles"] = ["array", new InRule(new[] { "reader", "writer" })]
});
```

A builder's quoted declaration remains one complete rule, so commas, quotes, newlines and pipes inside choices are preserved. Inclusion compares scalar text strictly; exclusion also rejects numerically equal spellings, as with the string declarations. Collection inclusion still requires an explicit `array` rule. Messages and replacers receive the complete parsed choices; an application replacer owns its own placeholder substitutions.

Builders snapshot collection containers at construction while retaining native leaf objects. String conversion happens on `ToString()` or during per-attribute rule preparation for each validation run. Consequently later collection edits do not change the choices, while a retained stringable object's changed text can affect the next conversion. All wildcard declarations prepare before field validation, and each run keeps the prepared strings fixed. Numbers use PHP text (`NAN`, `INF`, exponent formatting); nested array parameters render as `Array`, following PHP's array-to-string observation. Unknown objects and native date objects raise `InvalidOperationException` when they cannot provide a PHP-style string.

Enums are supported as parameter shorthand through their backing values; represent pure case names with string-name attributes. Enum instances, dates and nonstringable objects used as candidate values cannot be implicitly cast by Laravel membership validation and raise `InvalidOperationException` in the native port. Use `EnumValidationRule<T>` for typed enum membership. Uploaded candidates retain the existing opaque-file behavior and do not use client filenames as paths.

## Conditional rule objects

Native arrays accept `RequiredIfRule`, `RequiredUnlessRule`, `ProhibitedIfRule`, `ProhibitedUnlessRule`, `ExcludeIfRule` and `ExcludeUnlessRule` directly. Fluent file policies accept them through `Rules(...)` as well:

```csharp
var validator = new FileValidator(new Dictionary<string, object[]>
{
    ["photos.*"] = [new RequiredIfRule(() => uploadsRequired), "file"],
    ["internal"] = [new ExcludeUnlessRule(includeInternal), "string"]
});
```

A boolean condition emits the corresponding keyword or an empty declaration. Required builders also accept a nullable boolean, treating null as false before applying `If`/`Unless`. Empty declarations do not remove an addressed field from selected output; an active exclusion does.

Callbacks are prepared once per concrete rule occurrence after binding the input paths and before any field validation begins. A wildcard with three matches invokes its condition three times; a group with no matches invokes none. All conditions are prepared even when a later `bail` or `StopOnFirstFailure` prevents that field from being checked. Reusing one object in multiple rule positions preserves separate conversions. Callback exceptions propagate before field callbacks run.

`FileValidator` receives data at validation time, so conditions prepare on every `Validate`, `Validated` or `Safe` call. Their results remain fixed for that run, and a subsequent call can observe changed captured state. This corresponds to Laravel's data-bound rule parsing and `setData` recompilation; constructor configuration snapshots the delegate, rather than a single boolean result for all future data. HTTP filters therefore refresh conditions for each request. Manual `ToString()` still evaluates its condition on every conversion.

The six builders remain generated by `tools/generate-conditional-rule-builders.py`; `--check` verifies that their native declaration contract stays in sync with the generator.

## Native enum rule objects

Place an `EnumValidationRule<T>` directly in a native declaration array. The validator snapshots its restrictions and tests the original native value, including a typed enum whose JSON representation differs from its backing string:

```csharp
var validator = new FileValidator(new Dictionary<string, object[]>
{
    ["status"] = ["required", new EnumValidationRule<Status>().Only(Status.Done)]
});
var selected = validator.Safe(new Dictionary<string, object?> { ["status"] = Status.Done });
// selected.Input("status") remains a Status instance.
```

String backing values use `JsonStringEnumMemberNameAttribute`; other CLR enums use their integer values. `Only` and `Except` accept typed cases, typed enumerables and Laravel `IArrayable` containers such as `Collection`. A nonempty `Only` list takes precedence over `Except`. Restrictions must contain declared cases of the target enum. Unknown values and instances of a different enum type fail. Native membership checks preserve the supplied value; they do not convert scalar request input into an enum instance.

Every CLR enum has an integer backing type. Use `.InstancesOnly()` to model a PHP pure enum: declared instances pass, scalar inputs fail, and the string representation uses case names. The mode and restrictions snapshot together. `ToString()` emits the quoted `in` representation; constructing an enum rule object retains its enum-specific membership behavior.

Weak backing conversions follow the pinned PHP runtime. Both booleans become numeric strings (`false` becomes `"0"`), and representable floats truncate through a signed integer when converting to a string-backed case. Large/non-finite floats use PHP's string fallback. Stringable objects can match string-backed cases; they do not supply integer-backed cases. Arrays, nonstringable objects and native date objects fail. Optional, `nullable`, `sometimes`, `bail`, wildcard messages and multipart validation use the normal native pipeline.

`ToJsonRule()` remains usable as a registered or direct callback: it selects native values in `FileValidator` and JSON values in `JsonValidator`. Native enum messages use the stable `enum` key, including `attribute.enum`, and can be overridden with `ToJsonRule(message)`. The reference adapter maps PHP's enum-rule class message key to `enum`.

## Native database validation

`exists:table,column` and `unique:table,column,ignore,idColumn,...` use the same `IPresenceVerifier` and SQLite adapters as JSON database validation. Configure `FileValidationOptions.PresenceVerifier`, pass a verifier to `Validate`, `ValidateOrThrow`, `Validated` or `Safe`, or register a scoped `IPresenceVerifier` for `WithFileValidation` to resolve lazily. A configured verifier takes precedence over HTTP service resolution; an explicit per-call verifier overrides configuration.

```csharp
var verifier = new SqlitePresenceVerifier(connection);
var validator = new FileValidator(new Dictionary<string, object[]>
{
    ["account_id"] = ["required", "exists:accounts,id"],
    ["email"] = ["required", new UniqueRule("users", "email")
        .Where("account_id", "7").Ignore(currentUserId)],
    ["photo"] = ["nullable", "file"]
}, options => options.PresenceVerifier = verifier);
var selected = validator.Safe(input.AllInput());
```

Direct `ExistsRule`/`UniqueRule` builders, including `ForModel<T>()`, `IgnoreModel`, conditions and query callbacks, are snapshotted at construction. Register reusable named builders in `FileValidationOptions.DatabaseRules`; string declarations can then use those names. Fluent file policies also accept database builders through `Rules(...)`. A verifier is needed only when an eligible database rule runs. Empty-array `exists`, optional missing/blank values, `nullable`, exclusions and prior failures on that field avoid unnecessary queries or service resolution. Missing table parameters raise `ArgumentException` when a reached rule needs them. Verifier and database exceptions propagate to the caller.

Scalar query values retain their native types and original objects. Array `exists` compares the returned multi-count with the number of distinct PHP-style string values; the verifier receives the original entries, including duplicates. `unique` binds wildcards in its parameters and resolves bracketed ignore IDs such as `[users.*.id]` from current native validation data, including prior exclusion removals. Messages and replacers receive the bound database parameters. Connections, explicit columns, ignored-ID normalization and extra conditions share the existing database-rule implementation.

Literal dot/star keys retain Laravel's protected-name behavior when guessing a database column. Those internal tokens are process-specific; supply an explicit physical column for such fields, for example `unique:users,email`. Reference generation normalizes only the random token text while checking that the protected column name is retained.

PHP uploads have a server path string; `IFormFile` does not expose that identity. If an upload appears inside an `exists` array or as a bracketed ignore ID, configure `DatabaseStringValue` with the application's server-side identity mapping. This adapter is used for string comparison only; query values still reach the verifier unchanged. Without the adapter, the port raises `InvalidOperationException` rather than deriving a path from the client filename. Nonstringable objects and date objects likewise cannot supply implicit PHP strings. Applications remain responsible for mapping native query values accepted by their chosen verifier; the SQLite verifier expects supported scalar database values.

## Native regular expressions

`regex` and `not_regex` accept PHP-delimited PCRE2 patterns, including modifiers. A pattern containing `|` must use a rule array so the pipe remains part of the pattern:

```csharp
var validator = new FileValidator(new Dictionary<string, object[]>
{
    ["code"] = ["required", "regex:/^(foo|bar)$/i", "not_regex:/bar/i"]
});
```

Strings and numbers are eligible; booleans, collections, stringable objects and uploads fail either rule. Numbers use PHP-style text, including `NAN`, `INF` and `-INF`. Parameters retain commas. Missing pattern parameters raise `ArgumentException` when an eligible nonblank value reaches the rule. Invalid delimiters, modifiers, compilation failures, malformed UTF-8 in `/u` mode and match-limit errors fail both rules. Ordinary optional, `nullable`, `sometimes` and `bail` behavior still applies.

Patterns use the 8-bit PCRE2 engine through centrally pinned PCRE.NET 1.4.1 (PCRE2 10.47), with independent match buffers for concurrent validation. Ordinary .NET strings encode as UTF-8; the native fixture adapter preserves invalid PHP bytes through surrogate escapes. `/u` enables UTF-8 and Unicode properties and rejects `\C`, following PHP 8.4. Supported modifiers are `i`, `m`, `n`, `s`, `x`, `A`, `D`, `U`, `J`, `u` and `r`; PHP's no-op `S`/`X` are accepted. Match and recursion limits are 1,000,000 and 100,000, matching the reference runtime defaults. No PHP process is required at runtime.

The replay suite is generated with PHP's pinned PCRE2 10.44. The shipped engine is newer; PCRE2 syntax changes and Unicode database changes between these versions can affect patterns beyond the recorded reference cases. This API does not promise arbitrary-pattern equivalence across PCRE2 versions. The existing `RegexValidationRule` remains the explicit .NET regular-expression adapter and keeps its .NET pattern syntax and timeout options.

## Exclude native values

Native declarations support `exclude`, `exclude_if`, `exclude_unless`, `exclude_with` and `exclude_without`. Excluded fields and their descendants are omitted from `Validated` and `Safe` output, including when an addressed parent would otherwise retain its full value. Exclusion does not mutate the request map or read upload streams.

```csharp
var validator = new FileValidator(new Dictionary<string, object[]>
{
    ["enabled"] = ["boolean"],
    ["photo"] = ["exclude_if:enabled,false", "required", "file"]
});
var selected = validator.Safe(input.AllInput());
```

`exclude_if:other,value,...` excludes on a matching dependent value; it does nothing when the reference is absent. `exclude_unless` excludes on a nonmatch, including an absent reference unless it matches a null parameter. Boolean-rule conversion and native weak comparisons follow the presence rules. `exclude_with:other` checks presence of the first reference, including null. `exclude_without:other,...` excludes when any reference is missing or empty; a real zero-byte upload is present. References bind wildcard positions and support escaped dotted references.

Exclusions run even for absent fields and with `nullable` or `sometimes`. A reached exclusion stops later rules for that field. A preceding failure remains an error, and `bail` or a failed implicit presence rule can stop before the exclusion. Missing parameters throw when reached. Rule order also controls removal timing: a marked value remains visible to later dependent rules until its removal pass. Skipping an excluded descendant removes that descendant immediately, potentially leaving an empty parent; the final pass removes the remaining excluded rule-addressed values. Application callbacks see the current native data with original leaf objects.

The pinned Laravel validator restores literal dots/stars before recording exclusion names but checks exclusions against protected rule names. Consequently an exclusion on an escaped dotted field can target a matching nested rule while retaining the literal field, and a restored literal star does not match its protected name. The native port preserves these recorded quirks; prefer ordinary nested paths for exclusion policies.

## Presence policies

`present` requires the field key, allowing null or blank values. `filled` permits a missing field but requires a supplied value to be nonempty. `missing` rejects any supplied key, including null and blank values. `prohibited` allows absent/empty values and rejects nonempty values. These rules use original typed values, so an actual zero-byte upload is nonempty even though its JSON projection is null. Presence checks never open file streams.

```csharp
var validator = new FileValidator(new Dictionary<string, string>
{
    ["photo"] = "present|nullable|file",
    ["attachments.*"] = "filled|file",
    ["internalUpload"] = "prohibited"
});
var policy = new FileValidationRule().Nullable().Rules("present");
```

`present`, `filled` and `missing` are implicit: they run for null/blank/missing values as appropriate, and a failure stops later checks on that field. `nullable` does not suppress them. A failed `prohibited` rule continues unless `bail` stops it. `sometimes` skips the entire policy for missing fields. Literal declarations preserve rule order; put an implicit presence rule before `file` when its failure should prevent the type check. Builder `Rules(...)` appends after the base constraints. Explicit fields are evaluated before wildcard expansions, and all failures share the ordinary labels, messages, first-failure option and HTTP 422 response.

## Presence depending on other fields

File declarations also support `required_with`, `required_with_all`, `required_without`, `required_without_all`, `present_with`, `present_with_all`, `missing_with`, `missing_with_all` and `prohibits`.

| Rule | Condition |
| --- | --- |
| `required_with:a,b` | Require a nonempty value when any referenced field is nonempty |
| `required_with_all:a,b` | Require a nonempty value when all referenced fields are nonempty |
| `required_without:a,b` | Require a nonempty value when any referenced field is missing/empty |
| `required_without_all:a,b` | Require a nonempty value when all referenced fields are missing/empty |
| `present_with:a,b` / `present_with_all:a,b` | Require the key when any/all referenced keys exist, including null values |
| `missing_with:a,b` / `missing_with_all:a,b` | Forbid the key when any/all referenced keys exist |
| `prohibits:a,b` | A nonempty value prohibits nonempty referenced values |

These checks use original uploads, so a selected zero-byte file can trigger another file's requirement. `required_with:rows.*.photo` on `rows.*.receipt` binds to the same concrete row. Dotted paths, escaped literal keys and quoted CSV parameters follow the shared field-reference conventions. No file streams are opened. The required/present/missing families are implicit and stop later checks after failure; `prohibits` follows ordinary nullable/blank guards and needs `bail` to stop later constraints.

Reference-list messages join labels with ` / `. Required/present/missing families replace `:values`, `:Values` and `:VALUES`; `prohibits` replaces the corresponding `:other` variants. Referenced labels are inserted after positional replacement, so a `:position` inside another field's label remains literal. Use a static label for references when that is the intended message. Application replacers receive the bound reference parameters. Present/missing dependency rules require at least one parameter when evaluated; `sometimes` can skip evaluation on a missing field. Parameterless `required_with_all` and `required_without_all` retain Laravel's empty-list behavior and require a nonempty value.

### Value-conditioned presence

`required_if:flag,value` / `required_unless:flag,value` require a nonempty value when the flag matches / does not match. `present_if` / `present_unless` require the key under those conditions; `missing_if` / `missing_unless` forbid the key. `prohibited_if` / `prohibited_unless` forbid a nonempty value. Multiple comparison values are allowed. All eight rules require a reference and at least one comparison value when evaluated.

```csharp
var conditional = new FileValidator(new Dictionary<string, string>
{
    ["rows.*.enabled"] = "boolean",
    ["rows.*.receipt"] = "required_if:rows.*.enabled,true|file",
    ["privateUpload"] = "prohibited_unless:access,internal"
});
```

Conditions read the original typed input. Laravel's loose comparison applies to ordinary scalar values; actual boolean/null flags use strict comparisons after converting literal `true`, `false` or `null`. A flag declared with the exact bare `boolean` token also converts lowercase boolean comparison parameters. `boolean:strict`, `bool` and differently cased declarations validate boolean types but do not provide that conversion hint. `required_if` skips a missing reference; the other families compare it as null. Wildcards bind both references and comparison parameters to the same row.

Native `boolean` accepts booleans, integer 0/1 and strings `"0"`/`"1"`; `boolean:strict` accepts only booleans. Floating-point 0/1 are rejected. Native `array` accepts maps/lists and optional allowed keys. These declarations allow mixed multipart flags and uploads in one validator. A file reference remains an object for conditions, rather than the JSON null used for transport: boolean comparisons can use its truthiness, while comparisons to strings never invent a PHP temporary filename. No streams are opened.

The required/present/missing conditionals are implicit and stop later checks after failure. Prohibition conditionals use ordinary nullable/blank guards and continue unless `bail` applies. Messages use actual flag values for the `if` families and listed comparison values for `required_unless`/`prohibited_unless`. Laravel's `present_unless`/`missing_unless` replacers use only the first comparison value and lowercase placeholders. Referenced labels and value aliases follow the shared message options, including the reference's late unescaped-dot lookup.

### Consent-conditioned presence

`required_if_accepted:consent` and `required_if_declined:consent` require a nonempty upload when another field has an accepted or declined value. `prohibited_if_accepted` and `prohibited_if_declined` forbid a nonempty upload under those conditions. All require at least one parameter; later parameters are ignored. References bind to the same wildcard row and use original typed input without opening streams.

Accepted values are exactly `"yes"`, `"on"`, `"1"`, integer 1, true and `"true"`; declined values are `"no"`, `"off"`, `"0"`, integer 0, false and `"false"`. Matching is case sensitive and rejects floating-point 0/1, arrays, files and null. A boolean declaration on the flag does not change this strict membership check. Required conditionals are implicit; prohibition conditionals honor ordinary nullable/blank guards. `sometimes` and `bail` retain their normal behavior. Message replacers substitute only `:other` and its case variants, with raw reference labels inserted after positional placeholders.

```csharp
var consent = new FileValidator(new Dictionary<string, string>
{
    ["rows.*.receipt"] = "required_if_accepted:rows.*.consent|file",
    ["privateUpload"] = "prohibited_if_declined:consent"
});
```

### Consent field validation

`accepted` and `declined` validate the consent field itself using the exact strict values above. `accepted_if:mode,publish` and `declined_if:mode,publish` require those values only when another field matches any listed comparison value. They use the same dependency comparison, boolean declaration hints, wildcard binding and message formatting as `required_if`. Both conditional forms require at least two parameters when evaluated.

```csharp
var publication = new FileValidator(new Dictionary<string, string>
{
    ["consent"] = "accepted_if:mode,publish",
    ["document"] = "required_if_accepted:consent|file"
});
```

All four consent field rules are implicit: `nullable` does not suppress them for null, blank or missing fields, and failure stops later constraints. `sometimes` skips a missing field's entire policy. Conditional messages use the actual referenced value and support `:other`/`:value` case variants and value aliases. Use string declarations for standalone consent fields; fluent `FileValidationRule` starts with a separate `file` constraint.

## Text, numbers and comparisons

Typed validators can validate ordinary fields alongside uploads. `string` requires a string; `integer` follows PHP's integer filter, including true and whole-valued floats, while `integer:strict` accepts native integral values only. `numeric` accepts numbers and numeric strings; `numeric:strict` rejects strings. Numeric strings may have signs, exponents and ordinary ASCII whitespace, but vertical tab and form feed are rejected. The first parameter must be exactly `strict` to enable strict mode.

`decimal:2` requires exactly two written fractional digits; `decimal:1,3` allows a range. Native floating-point values use PHP's 14-digit string precision. Scientific notation strings fail decimal-place validation even if `numeric` accepts them. A missing decimal parameter raises `ArgumentException` when evaluated; ordinary missing/blank/nullable guards can skip it.

```csharp
var invoice = new FileValidator(new Dictionary<string, string>
{
    ["title"] = "required|string|min:3",
    ["quantity"] = "required|integer|min:1",
    ["amount"] = "required|decimal:2|between:1,1000",
    ["total"] = "numeric|gte:amount",
    ["document"] = "required|file"
});
```

Size rules measure numeric values when the field declares `numeric`, `integer` or `decimal`, collections by entry count, files in kilobytes, and other values by PHP-style string length in Unicode code points. Decimal strings retain arbitrary precision; bounds and values do not round through .NET `decimal`. Size messages choose `.numeric`, `.array`, `.file` or `.string` variants from the declared policy, with numeric declarations taking precedence.

`gt`, `gte`, `lt` and `lte` compare against a referenced field or numeric literal. Numeric values compare numerically; other referenced values must have the same PHP-style type and compare by size. Dotted/escaped references and wildcards work for native uploads as well as scalar values. Only the first comparison parameter is used, and a missing parameter raises `ArgumentException` when evaluated. Comparison-induced numeric classification applies to that rule and resets before the next rule. Thus `gte:other|size:2` on the string `"10"` can pass by comparing numerically and then checking two characters when no numeric declaration exists.

Comparison message replacers substitute only lowercase `:value`, using the referenced size or the reference label when missing/null. Other placeholders remain literal. Labels are looked up after Laravel restores escaped dots, matching the shared reference message behavior. File size comparisons use metadata and never open streams.

## Digit counts

`digits:4` requires exactly four ASCII digits. `digits_between:2,6`, `min_digits:2` and `max_digits:6` bound the count. Strings retain leading zeroes; signs, spaces, decimal points, exponent notation and non-ASCII digits fail. Numbers use PHP's string conversion, including 14-digit floating-point precision: a whole-valued float such as 12.0 can pass `digits:2`. Booleans, collections and uploads fail without opening file streams.

These are ordinary rules: missing and blank fields skip them, `nullable` skips null, and a failure continues unless `bail` applies. Add `required` when a code must be supplied. They do not make later size checks numeric; `digits:2|max:3` checks two digits and then a string length of at most three, while `numeric|digits:2|max:3` also compares the number against three.

Digit rules require one parameter, or two for `digits_between`, when evaluated. Extra parameters are ignored for validation but preserved for application replacers. Counts follow Laravel's loose parameter comparisons; raw parameter spelling appears in messages. Templates use lowercase `:digits`, `:min` and `:max`, and support shared attribute labels and positions. Literal/camel-case rule names normalize to the same declarations.

```csharp
var documents = new FileValidator(new Dictionary<string, string>
{
    ["code"] = "required|digits:4",
    ["document"] = "required|file"
});
```

## Exact multiples

`multiple_of:0.3` accepts exact decimal multiples such as `0.9` and `10.5`, without floating-point remainder errors. Signed numbers, numeric strings and exponent notation follow Laravel's numeric parsing. Decimal strings retain arbitrary precision; native floating-point values use PHP's 14-digit string form. Zero passes for a nonzero numeric divisor; a zero or nonnumeric divisor fails. Booleans, collections and uploads fail without opening file streams.

The rule requires a parameter when evaluated and uses only the first parameter. Missing/blank fields skip it, `nullable` skips null, and `bail` stops later checks after failure. Add `required` when needed. It does not make subsequent size rules numeric. Messages replace only lowercase `:value` with the raw divisor; `:Value` and `:VALUE` remain literal. Wildcard labels, application replacers and HTTP errors use the shared validation contracts.

```csharp
var quantities = new FileValidator(new Dictionary<string, string>
{
    ["quantity"] = "required|multiple_of:0.3",
    ["document"] = "required|file"
});
```

## Collection shape

`list` requires an array/map whose keys appear in order as 0 through count minus one. Empty collections pass. A sparse, reordered or named-key map fails. A `list` declaration also selects collection size messages, like `array`.

`array_keys:name,photo` allows any subset of those immediate keys, matching `array:name,photo`. `required_array_keys:name,photo` requires all listed keys while allowing extras; `in_array_keys:name,photo` requires any one. A key whose value is null counts, and uploaded-file values remain present. Numeric key spelling is strict: index 1 does not satisfy `01`. These checks use original collections without opening file streams.

```csharp
var groups = new FileValidator(new Dictionary<string, string>
{
    ["groups"] = "required|list|min:1",
    ["groups.*"] = "array_keys:receipt,title|required_array_keys:receipt,title",
    ["groups.*.receipt"] = "required|file",
    ["groups.*.title"] = "required|string"
});
```

All four rules use ordinary missing/blank/nullable guards and continue after failure unless `bail` applies. `array_keys` requires a parameter when evaluated. Parameterless `required_array_keys` accepts collections, while parameterless `in_array_keys` fails on present values. `array_keys`, `required_array_keys` and `in_array_keys` alone do not select collection size messages; add `array` or `list` when that declaration is intended.

Messages replace `:values`, `:Values` and `:VALUES` using key aliases. `array_keys` additionally replaces `:unexpected`, `:Unexpected` and `:UNEXPECTED` with the unexpected keys in input order. The capitalized form uppercases the first character of the complete list. A message lookup on an escaped literal dotted field uses Laravel's late unescaped path lookup, which can leave the unexpected-key list empty.

Laravel protects literal `.` and `*` input keys before these non-dependent rules run, so listing either key does not match it. This also applies to the allowed-key form of `array`. Unexpected-key diagnostics retain those protected names, including a process-specific marker. Reference fixtures normalize only its identifier and preserve marker structure and placeholder casing. Aliases for protected keys remain unused.

## JSON metadata

`json` validates a JSON document carried as an ordinary field alongside uploaded content. It shares the strict syntax checker with JSON validation, including surrogate-pair and nesting limits. It accepts scalar JSON documents as well as arrays/objects, rejects trailing content and comments, and leaves the original field unchanged.

```csharp
var metadata = new FileValidator(new Dictionary<string, string>
{
    ["metadata"] = "required|json",
    ["document"] = "required|file"
});
```

Native scalar conversion follows Laravel: finite numbers and true can form valid numeric JSON, while false, actual null, collections, ordinary objects and uploads fail. A string containing `null` is valid JSON. Reference objects overriding `ToString()` can supply a document; conversion happens only when the rule executes. Their properties are not serialized for path discovery. Stringable empty text is evaluated and fails rather than receiving the blank-string guard.

Missing/blank strings skip this ordinary rule, `nullable` skips actual null, and `bail` stops subsequent checks after failure. Use `required` when metadata must be supplied. Validation does not read uploaded content as JSON or use client filenames.

The native path projection represents stringable reference leaves as null without calling `ToString()`, and nonfinite numbers as named JSON strings so path discovery does not throw. Custom callbacks still receive original values through `NativeValue`, `NativeInput` and `GetNativeValue`; their JSON `Value`/`Input` views contain that projection. NaN and infinities fail `json` while retaining the pinned runtime's native numeric-rule behavior. JSON-only validation keeps its existing input contract.

## Text policies

`ascii` uses Laravel's portable-ASCII set: printable ASCII, tab, newline, carriage return, U+0010 and U+0013. `alpha` permits Unicode letters and combining marks; `alpha_num` also permits Unicode numbers; `alpha_dash` additionally permits ASCII dashes and underscores. The exact first parameter `ascii` restricts these three rules to ASCII. They reject spaces and trailing newlines when evaluated. `alpha` requires a string, while the number/dash forms also accept native numeric values through PHP-style string conversion.

`lowercase` and `uppercase` require strings unchanged by the corresponding full case conversion. They validate rather than transform. `base64` requires a canonical Base64 string, including padding and zero unused bits; it does not decode or validate uploaded file contents. Booleans, collections, stringable objects and uploads fail these string-only checks.

```csharp
var text = new FileValidator(new Dictionary<string, string>
{
    ["slug"] = "required|alpha_dash:ascii|lowercase",
    ["label"] = "required|alpha",
    ["encoded"] = "required|base64",
    ["document"] = "required|file"
});
```

These rules use ordinary missing/blank/nullable guards and continue after failure unless `bail` applies. They leave accepted values unchanged and never open file streams. Error labels, wildcard positions and application replacers follow the shared contracts.

Alphabetic and casing predicates come from exhaustive observations of the pinned PHP mbstring and PCRE runtimes, which use different Unicode versions. The managed lookup covers every Unicode scalar without relying on host casing/category tables. This preserves cases such as U+1C89 changing under lowercase while failing the reference PCRE alphabetic check. The data generator validates runtime versions, source hashes and an exhaustive fingerprint; applications need no PHP dependency.

## Identifiers, addresses and colors

`ip`, `ipv4` and `ipv6` validate address syntax without network access. IPv4 requires the complete dotted form without leading zeroes; abbreviated addresses and bracketed/scoped IPv6 literals fail. IP and MAC rules accept scalar/stringable conversion, so a typed .NET `IPAddress` can be supplied directly. Uploaded files are not converted to client filenames or inspected as addresses.

`mac_address` accepts consistent colon-separated or dash-separated byte pairs, or the dotted four-hex-digit form. Mixed separators and bare twelve-digit strings fail. `hex_color` requires a string starting with `#` followed by 3, 4, 6 or 8 hex digits. Its pinned Laravel expression also accepts a final line-feed. Values are validated without normalizing their spelling or case.

`uuid` and `ulid` require strings. Unconstrained UUIDs use the canonical hyphenated hex form, including nil/max UUIDs. One version parameter, such as `uuid:4`, uses Laravel's version-aware parser and its accepted alternate representations. Literal `max` selects the max UUID; other version parameters follow PHP integer conversion, and multiple parameters disable the version constraint. ULIDs use the 26-character case-insensitive alphabet and reject an overflowing first character.

```csharp
var identifiers = new FileValidator(new Dictionary<string, string>
{
    ["address"] = "required|ipv4",
    ["id"] = "required|uuid:4",
    ["event"] = "ulid",
    ["color"] = "hex_color",
    ["document"] = "required|file"
});
```

These rules use ordinary missing/blank/nullable guards, respect `bail`, retain shared message/wildcard behavior and never open file streams. Version parsing is shared with JSON validation. The PHP reference environment locks Symfony UID and Ramsey UUID and verifies their installed source commits; applications do not acquire those PHP dependencies.

## URLs

`url` validates string fields with Laravel's default protocol set and URL structure. `url:https` restricts a link to HTTPS, while `url:https,foo` also permits a custom scheme. This syntax check performs no network lookup and leaves the accepted string unchanged. Uploaded files, typed URI objects and stringable objects fail rather than being converted to URLs.

```csharp
var links = new FileValidator(new Dictionary<string, string>
{
    ["link"] = "required|url:https",
    ["backup"] = "url:foo",
    ["document"] = "required|file"
});
```

Protocol overrides are case-insensitive pattern fragments as in Laravel; `url:f.*` can match `foo://`. They use .NET regex syntax with a bounded matching budget. Anchors, lookarounds and backreferences are evaluated against the original URL context, with the protocol capture numbering retained. Invalid/unsupported expressions and timeouts fail validation. The fixed URL structure uses a non-backtracking expression and IP parsing.

Host/path character categories and the long-s/Kelvin-sign ASCII case equivalents come from the pinned PCRE observations. Both BMP and supplementary characters use the same managed category lookup. Default protocols, international hosts, IPv6, credentials, paths, queries and fragments share the helper/JSON contracts. Ordinary missing/blank/nullable guards, `bail`, wildcard labels and error messages apply; no file streams are opened.

## Fluent policies and sizes

`new FileValidationRule()` starts with `file`. Configure it with `Required`, `Nullable`, `Sometimes`, `Bail`, `Types`, `Image`, `Encoding`, `Extensions`, `Min`, `Max`, `Size`, `Between`, `When` and `Unless`. `ToString()` returns normalized Laravel declarations, and `Passes(value)` checks a single supplied value. Later bound/type/extension calls update the builder; already constructed validators retain their snapshots.

Numeric size bounds are kilobytes measured as `IFormFile.Length / 1024`, with inclusive bounds and fractional sizes preserved. Human-readable `kb`, `mb`, `gb` and `tb` strings follow pinned Laravel's decimal conversion and rounding: `1mb` becomes 1,000 kilobytes, `1gb` becomes 1,000,000, and `1tb` becomes 1,000,000,000. Thus `Max(1024)` and `Max("1mb")` have different limits. Suffixes are case insensitive and surrounding spaces are trimmed. Invalid suffixes fail during builder configuration. Trimming/case conversion follows PHP's ASCII behavior, and rounded negative zero remains `-0` in declarations.

File-size messages use `min.file`, `max.file`, `size.file` and `between.file`, with their ordinary bound placeholders. Generic `min`/`max` templates are also supported. Submitted files retain object semantics for `:input`. Attribute labels and positional placeholders work on concrete/wildcard fields.

## Defaults and application rules

`FileValidationRule.Default()` (also `Defaults()`) returns the configured default, or a fresh unconstrained file policy. Register a fixed policy with `Defaults(policy)` or a factory with `Defaults(() => new FileValidationRule().Max("2mb"))`. A factory returning null falls back to a fresh policy. `ResetDefaults()` clears registration. Configure defaults at startup; fixed policies retain their identity and are mutable, so prefer factories when callers customize them. Constructing `new FileValidationRule()` does not apply global defaults. Named C# factory methods provide the equivalent of Laravel's file-rule macros.

`Rules(params object[])` appends supported file declarations, registered application rule names, or `JsonValidationRule` callbacks after the builder's constraints. Repeated calls append rather than replace. Typed validators and `Passes` preserve callbacks; `ToString()` represents them as `[callback]` and cannot round-trip them. Unsupported declarations still fail at construction.

```csharp
var policy = FileValidationRule.Default().Rules(new JsonValidationRule(context =>
{
    if (context.NativeValue is IFormFile file && !file.FileName.StartsWith("approved-", StringComparison.Ordinal))
        context.Fail("The :attribute filename must start with approved-.");
}));
```

Register named callbacks through `FileValidationOptions.CustomRules`, then reference them with `Rules("approved_name:approved-")` or a literal declaration. Names normalize case and underscores; built-in file rules retain precedence. Ordinary callbacks skip absent, blank and nullable-null values; implicit callbacks run for these values. `Sometimes()` skips absent fields entirely, and `Bail()` stops after the first failure. Validators snapshot declarations and callback registrations, while callback state remains the application's responsibility.

Callback `NativeValue` contains the original typed value; `Value` is the JSON projection, which represents uploaded files as null. `NativeInput` exposes the original input map, and `GetNativeValue("documents.0.file")` reads dotted paths with escaped literal keys. `HasNativeValue(path)` distinguishes an existing null from a missing key and retains strict numeric list indexes. Dependent callbacks receive wildcard references bound to the concrete field. Native properties are null and `HasNativeValue` returns false for JSON-only validation. `Messages`, `Attributes`, `Values` and `Replacers` use the shared validation formatting contracts, including wildcard labels and positional placeholders.

## Client extensions

`Extensions("PNG", "jpg")` normalizes allowed extensions to ASCII lowercase. Checks use the final client filename extension; they do not infer content from the filename or trust the client Content-Type as proof of content. Literal declaration parameters preserve their whitespace; rule names are trimmed independently. In literal declarations, use lowercase extension parameters, matching Laravel's comparison semantics. Numeric extension strings retain PHP loose equality, so an extension `00` matches an allowed `0`. An empty extension list on a builder removes the constraint.

The pinned PHP-upload rule blocks `php`, `php3`, `php4`, `php5`, `php7`, `php8`, `phtml` and `phar` extensions unless the parameters explicitly include `php`; the extension must still appear in the allowed list. This protection also applies independently to `mimes` and `mimetypes`, before opening the file stream.

## Content-based types

`Types("png", "jpg")` emits `mimes:png,jpg`. It detects the file's MIME type from its bytes and resolves that type to Symfony's preferred extension. It uses the complete pinned Symfony Mime v8.2.3 table of 1,848 preferred extensions. The client filename and Content-Type header do not determine the detected type. Both `jpg` and `jpeg` allow JPEG content. Type parameters retain case and whitespace, matching Laravel; use lowercase values.

`Types("image/png", "image/jpeg")` emits `mimetypes:image/png,image/jpeg`, which accepts either exact detected MIME type. `image/*` accepts that top-level type; `*/*` is not a global wildcard. Mixing forms, such as `Types("png", "image/png")`, emits `mimetypes:image/png|mimes:png`; **both constraints must pass**. `Extensions` adds a separate check on the client filename. An empty `Types()` call removes the type constraint. MIME failures use `mimes`/`mimetypes` message templates with `:values` substitution.

The default `LibmagicFileMimeTypeGuesser` uses Joveler.FileMagician 2.3.1 and its bundled libmagic 5.45 database. It reads up to libmagic's configured inspection limit (7 MiB), handles short/nonseekable reads, and leaves its supplied stream open. Each detection uses an independent native cookie. `FileValidator` detects once per field per validation, restores a seekable read lease's original position, then disposes that lease. An `IFormFile` implementation must return a disposable read lease from `OpenReadStream`, as ASP.NET Core's `FormFile` does; the underlying request file remains readable.

Native assets support Windows x86/x64/arm64, glibc Linux x64/arm/arm64 and macOS x64/arm64. The signature database is embedded in the framework assembly; preserve the matching native library assets supplied by NuGet. Package verification builds and runs an isolated NuGet consumer to verify native/database deployment. Unsupported deployments, including musl Linux, can provide a detector through `FileValidationOptions.MimeTypeGuesser`:

```csharp
var validator = new FileValidator(rules, options =>
{
    options.MimeTypeGuesser = applicationContentDetector;
});
```

Implement `IFileMimeTypeGuesser.GuessMimeType(Stream)` to return a MIME type or null. The stream starts at the file's beginning; leave it open. A shared implementation must support concurrent calls. Detector/I/O failures propagate; unavailable native assets do not silently bypass validation. Applications using Joveler.FileMagician directly must coordinate its global native initialization, or supply their own detector. File classification depends on the provider/database version, as it does with PHP's fileinfo extension.

The Windows dependency dynamically links LGPL libgnurx. The package includes its full license and corresponding source/build archive, plus the libmagic BSD notice. See [dependency notices](../LICENSE.libmagic.md). LaravelDotnet framework code remains MIT; the package's composite license expression also identifies the bundled third-party source components.

## Image types

`new FileValidationRule().Image()` adds Laravel's `image` rule. It accepts content whose detected type resolves to `jpg`, `jpeg`, `png`, `gif`, `bmp`, `webp`, `avif`, `heic` or `heif`. This includes the modern image formats in the pinned Laravel version. Other image families, such as TIFF and ICO, and HEIC/HEIF sequence extensions are rejected. As with Laravel, this is a MIME classification check; it does not decode pixels or verify that the entire file is a valid image.

```csharp
var avatar = new FileValidationRule().Required().Image().Max("2mb");
var illustration = new FileValidationRule().Image(allowSvg: true);
```

SVG is rejected by default. `Image(allowSvg: true)` emits `image:allow_svg`; the argument controls SVG acceptance and `Image(false)` still requires an image. The opt-in accepts SVG containing script, following Laravel's rule; it does not sanitize the document. Literal `image` parameters recognize the exact `allow_svg` token. Client PHP extensions remain blocked even with `image:php,allow_svg`.

Image rules compose with `Types`, `Extensions` and size bounds, sharing a single content detection per field. `ToString()` places `image` after the base metadata/MIME/size constraints, matching `ImageFile`'s custom-rule ordering. Image failures use the `image` message template and ordinary wildcard labels/positional placeholders. The filter preserves accepted content for the request handler.

## Image dimensions

`DimensionsValidationRule` builds ordered `dimensions:` declarations. `Width`, `Height`, `MinWidth`, `MinHeight`, `MaxWidth` and `MaxHeight` constrain raster header dimensions. `Ratio`, `MinRatio`, `MaxRatio` and `RatioBetween` accept numeric values or fraction strings such as `"16/9"`. Constraints retain insertion order; setting a key again updates its value in place. Constructor dictionaries and `When`/`Unless` are also supported.

```csharp
var avatar = new FileValidationRule().Required().Bail().Image().Max("2mb")
    .Dimensions(new DimensionsValidationRule().MinWidth(100).MaxWidth(2000).Ratio("1/1"));
```

`Dimensions(...)` snapshots and appends the declaration; repeated calls add constraints. Literal `dimensions:min_width=100,ratio=1/1` works in `FileValidator` too. Laravel's ratio tolerance is `1 / (max((width + height) / 2, height) + 1)`, rather than exact floating-point equality. Dimensions use the stored header orientation, without EXIF rotation. Invalid/missing image headers fail validation; a recognized raster evaluated without any parameters raises `ArgumentException`. Empty ratio values also raise `ArgumentException`, corresponding to the pinned PHP reference's invalid-argument failure.

The built-in `ImageHeaderDimensionsReader` supports PNG, JPEG, GIF, BMP, WebP (lossy, lossless and extended headers), TIFF (both byte orders), ICO, PSD, JPEG 2000 (raw codestream and JP2), IFF (ILBM/PBM), WBMP, XBM, Flash (FWS/CWS) and AVIF. HEIF is not recognized by the pinned PHP image-size runtime. Applications can provide `FileValidationOptions.ImageDimensionsReader` implementing `IImageDimensionsReader` to support other formats. Return `ImageDimensions` or null, leave the supplied stream open and support concurrent calls. The reader receives a stream at its beginning. Validation caches its result once per field, restores a seekable read lease's position and disposes the lease; reader/I/O failures propagate. Header reading does not decode pixels or prove the image is complete. Some truncated JPEG frames retain zero components, matching PHP's header behavior.

TIFF reads the first directory's integer width/height entries, including EXIF dimension tags, without applying orientation or following thumbnail directories. ICO selects the last entry with the greatest bit depth and treats a zero dimension as 256, matching PHP; even an incomplete icon directory can retain that fallback. PSD reads its stored canvas size. These formats can pass `dimensions` independently while failing Laravel's narrower `image` allowlist.

Header recognition follows PHP's metadata checks rather than a complete codec validator. BMP accepts its pinned DIB-size families, reads width as unsigned and normalizes negative height. WebP dimensions do not require a valid frame-sync marker or lossless signature byte. Recognized but invalid PNG/BMP/RIFF/JPEG 2000 headers fail without falling through to XBM text detection.

JPEG 2000 uses the size marker's canvas dimensions, without subtracting its origin; JP2 uses the first root codestream and rejects extended-length boxes, matching PHP. IFF reads a valid bitmap header and honors odd chunk padding. WBMP supports multi-byte dimensions up to PHP's 2,048 limit. XBM scans newline-delimited `#define` declarations and retains PHP's integer-prefix/name rules. The XBM fallback can scan the entire input, so use request limits and size checks with `Bail()` before dimension inspection.

Flash dimension inspection reads the FWS/CWS rectangle header and converts twips to whole pixels; it does not execute Flash content. FWS requires 32 bytes after the eight-byte file header. CWS requires at least 64 compressed bytes, matching PHP even when a shorter zlib stream is otherwise valid. It verifies decompression and the zlib checksum while retaining only the first 64 decompressed bytes. Compressed input is buffered and decompression can process the entire stream; enforce request/size limits before inspection. Valid trailing data and the declared file length do not affect dimensions. These metadata checks do not add Flash to the `image` allowlist.

AVIF uses a managed adaptation of the pinned PHP runtime's libavifinfo parser. It recognizes `avif`/`avis` brands and reads the primary item's associated dimensions and channel properties, including inheritance through tiled images and the reference's alpha/gain-map handling. Stored dimensions ignore rotation and mirroring. A bare size box is insufficient; missing required metadata, malformed containers and exhausted parser budgets fail validation. The parser can finish before compressed pixel data, so accepted dimensions do not prove that AV1 pixels can be decoded. Applications need no PHP, GD or AV1 decoder dependency for these checks.

The adaptation retains libavifinfo's bounds: primary IDs through 255, up to eight size and eight channel properties, 32 property associations, 16 tile links and three tile-reference levels. It stops before the 4,096th counted box and rejects box sizes above 4 GiB minus one. Unsupported box versions are skipped. Files exceeding those reference limits can use an application reader. Source hashes, the [BSD license and AOM patent notice](../LICENSE.avifinfo.md) are pinned and included in the NuGet package.

SVG dimensions pass without inspecting width/height when a sibling `image:allow_svg`, `mimes:svg` or explicit `mimetypes:image/svg+xml,image/svg` allows SVG, regardless of rule order. Otherwise SVG fails dimensions. This is the pinned Laravel behavior and does not sanitize SVG. MIME wildcard allowances alone do not opt in.

Dimension failures use `dimensions` messages with named placeholders such as `:width`, `:min_width`, `:ratio`, `:min_ratio` and `:max_ratio`. Wildcard attribute labels, positional placeholders, application replacers and HTTP 422 responses follow the shared validation contracts.

## Encoding

`Encoding("UTF-8")` adds `encoding:UTF-8` and validates every byte of the file. It checks whether the bytes are valid in that encoding; it does not guess an encoding, transcode content, or use the client Content-Type. A file can be valid in several encodings. Names are case insensitive but must be one of the 79 canonical names accepted by the pinned PHP 8.4.29 mbstring reference. Aliases such as `UTF8`, `US-ASCII` and `Latin1` are rejected, matching Laravel's name check. The full name list and provenance are in [the upstream manifest](../tools/upstream.json).

```csharp
var text = new FileValidationRule().Required().Bail().Max("2mb").Encoding("UTF-8");
var japanese = new FileValidationRule().Encoding("ISO-2022-JP");
```

The engine is managed .NET and supports all pinned Unicode, single-byte, CJK, mobile/carrier and stateful families. UTF-16/32 handle their default byte-order markers and explicit endian variants. UCS-2/4 retain their distinct validation semantics. ISO-2022 and carrier variants retain their accepted escapes and final-mode requirements; for example, JIS and strict ISO-2022-JP require a return to ASCII at end-of-file. Modified UTF-7, HZ, GB18030/2022 and EUC-TW retain their format-specific checks. No PHP runtime or platform code-page installation is needed by applications.

The builder places `encoding` after size constraints and before `image`. A later `Encoding(...)` call replaces the name; null, empty and `"0"` clear it, following the pinned builder's truthiness. Validators snapshot declarations. Invalid names and missing literal-rule parameters raise `ArgumentException` when a present value is evaluated; missing, blank and nullable values can skip the rule. Literal declarations use the first encoding parameter. The `encoding` message template replaces `:encoding` with the supplied spelling, alongside ordinary attribute/wildcard placeholders.

Encoding checks read the entire content into a temporary memory buffer, restore a seekable read lease's position and dispose the lease. Unlike MIME inspection, the check continues beyond 7 MiB. Accepted files remain readable to the handler. Configure body limits and put a size bound before `Encoding` with `Bail()` to stop before reading an oversized file. I/O failures propagate after lease cleanup.

Literal encoding rules also retain Laravel's non-file behavior: scalar values are checked as their PHP-style string form, and arrays recursively check string keys and values while ignoring non-string leaves. Such values still fail a separate `file` constraint. JSON-backed values retain the same blank/null/required handling as native values.

## Reference coverage

`file-validation` contains 2,564 cases: 70 original assertions/exception expectations from all 23 pinned `ValidationFileRuleTest` methods plus 2,494 size, extension, MIME/image/encoding, human-unit, builder, application-rule and presence cases evaluated by the locked Laravel runtime. A separate builder exception records the original invalid image-size conversion. The reference adapter uses temporary Symfony files with declared size metadata and the pinned Laravel filename-to-MIME mapping for metadata-only fake uploads; content uploads use real fileinfo detection. Temporary files are cleaned up. Its `fake()->image()` assertion reuses the pinned PNG because that assertion checks MIME classification only, avoiding a GD dependency. Content samples include the pinned PNG/SVG, a script-bearing SVG, text, PDF, XML, JSON, empty/binary data, image format headers and valid/invalid UTF-8. Three rejected human-size suffix cases are also verified. The exporter captures and verifies only the known upstream null-MIME and null-content encoding deprecations. Source, image and MIME-table hashes are pinned.

`encoding-validation` evaluates 639 samples through Laravel's file-content encoding rule for all 79 names (50,481 evaluations), includes invalid-name exception messages, and independently evaluates 37,060 escape/data combinations across ten stateful families. `encoding-byte-validity` records exhaustive one/two-byte membership, CJK three/four-byte units, shifted UTF-7/HZ units and 91 mode profiles with refined transitions. .NET tests compare these facts across approximately fifteen million byte inputs, exercise the public file API for every Laravel sample, and cover stream failures, short reads, late invalid bytes, policy snapshots, messages and multipart byte preservation.

`dimensions-validation` replays all six pinned `ValidationDimensionsRuleTest` methods (14 builder assertions and two messages), all 52 assertions in `testValidateImageDimensions`, and the two failure/two message assertions in `testNestedAttributesAreReplacedInDimensions`. It adds 312 constraint/presence cases and 5,573 PHP-evaluated image-header/truncation observations. Regenerate it with `tools/fixtures.ps1 -Suite dimensions-validation -Check` and the locked PHP runtime. Native reader replacement, short reads, request-stream ownership, wildcard messages and multipart byte preservation have additional .NET coverage.

`avif-dimensions` adds 592 samples: 80 owned encoded/constructed containers and 512 deterministic byte mutations. PHP evaluates 11,960 recorded prefixes and 1,184 Laravel dimension/image checks. Cases cover primary-property selection, alpha, gain maps, tiled inheritance, extended/open box sizes, unsupported versions, malformed inputs and parser limits. Encoded opaque/transparent samples are stored as fixed bytes; fixture regeneration requires no image encoder. Tests also exercise nonseekable short reads, I/O failures and multipart preservation. `tools/fixtures.ps1 -Suite avif-dimensions -Check` requires PHP 8.4.29; `avifinfo-notices` reproduces the packaged notices from pinned sources.

`file-presence-validation` replays 27 validation assertions and six message assertions from four pinned presence-test methods, plus 443 native upload/presence/order cases. Its constructed Symfony empty-path filesystem-file case maps to a null upload; `IFormFile` represents an actual upload, including a selected zero-byte file. PHP Countable inputs use corresponding .NET collections. The fixture records this adaptation explicitly. Additional .NET tests cover callback stopping, metadata-only checks, wildcard labels, first-failure behavior and multipart rejection. Reproduce it with `tools/fixtures.ps1 -Suite file-presence-validation -Check` and the locked reference runtime.

`dependent-file-presence` replays 85 assertions and 19 explicit message assertions from ten pinned methods, plus 1,839 native/guard/parameter/message cases. It records error keys as well as messages, and shares the presence fixture's explicit native adaptations. A shared PHP harness normalizes irrelevant eval filenames so moving exporter code does not change reference data. Additional .NET checks cover JSON message parity, typed key lookup, callback stopping and row-specific multipart dependencies. Reproduce it with `tools/fixtures.ps1 -Suite dependent-file-presence -Check`.

`value-file-presence` contains 6,624 cases, including 84 original assertions from nine pinned methods, 24 explicit message assertions and two original count assertions. Native matrices exercise eight value-conditioned presence rules, boolean declaration hints, strict type distinctions, missing/null values, wildcard binding, guards, parameter failures and message aliases. PHP float sentinels preserve integer/float distinctions through JSON. Reproduce it with `tools/fixtures.ps1 -Suite value-file-presence -Check`.

`consent-file-presence` replays 22 original assertions from four methods within 736 cases covering strict accepted/declined values, native uploads, guards, parameter counts and wildcard messages. Reproduce it with `tools/fixtures.ps1 -Suite consent-file-presence -Check`.

`native-acceptance` contains 3,162 cases, including 62 original assertions and eight explicit message assertions from four methods. It covers strict consent membership, conditional flags, boolean hints, native uploads, guards, parameter errors and message/wildcard binding. HTTP checks combine consent and document validation and verify that accepted uploads retain their content. Reproduce it with `tools/fixtures.ps1 -Suite native-acceptance -Check`.

`native-scalar-validation` contains 1,218 cases, including 87 original assertions from seven methods. It retains the original decimal method's high-precision literal/reference comparisons and error-key assertions. Additional cases cover native type distinctions, numeric/string/collection/file sizing, strict modes, guards, wildcard references, parameter errors, rule order and message variants. PHP nested size-message maps flatten to the .NET options' dotted keys. HTTP tests combine invoice fields and uploaded content. Reproduce it with `tools/fixtures.ps1 -Suite native-scalar-validation -Check`.

`native-comparisons` replays all twelve original greater/less-than, inclusive comparison, placeholder and message methods: 73 validation assertions and 40 explicit message assertions. The reference adapter substitutes small Symfony subclasses for PHPUnit mocks and overrides only the configured `getSize`/`isValid` metadata. It preserves their exact sizes; irrelevant paths/client names normalize to `reference.txt`. C# metadata files throw if a rule opens their streams. Constructor-supplied labels and nested translator message variants are captured and verified. Reproduce it with `tools/fixtures.ps1 -Suite native-comparisons -Check`.

`native-digits` contains 358 cases, including all 17 original assertions from `testValidateDigits`. Native matrices cover types, guards, bounds, parameter failures, size classification and wildcard messages. HTTP checks preserve leading zeroes and accepted upload content; application replacers retain unused parameters and obey `bail`. Reproduce it with `tools/fixtures.ps1 -Suite native-digits -Check`.

`native-multiple-of` contains 356 cases, including all 60 original provider rows and 60 explicit message assertions from `testValidateMultipleOf`. It checks native types, decimal precision, zeroes, signs, exponents, guards, parameter behavior, size classification and wildcard messages. A shared JSON check verifies placeholder casing; HTTP tests accept an exact decimal quantity and preserve uploaded content. Reproduce it with `tools/fixtures.ps1 -Suite native-multiple-of -Check`.

`native-arrays` contains 257 cases, including 13 original validation assertions and two explicit messages from seven methods. It checks list order, key constraints, native uploads, guards, parameters, protected keys, size classification and message aliases. Shared JSON checks cover protected keys and unexpected-key messages; multipart tests reject extra keys and sparse groups before handlers while retaining accepted content. Reproduce it with `tools/fixtures.ps1 -Suite native-arrays -Check`.

`native-json` contains 180 cases, including all six original assertions from `testValidateJson`. It covers native scalars, stringable values, nonfinite numbers, syntax/depth limits, guards and wildcard messages. Additional .NET checks verify deferred conversion, property isolation, native callback values and multipart metadata/content preservation. Reproduce it with `tools/fixtures.ps1 -Suite native-json -Check`.

`native-text` contains 546 cases, including 63 original assertions from thirteen methods. It covers Unicode/ASCII alphabetic modes, casing, canonical Base64, native types, guards, parameters and wildcard messages. The companion `unicode-text-properties` dataset records all 1,112,064 scalars in 2,563 ranges, and .NET verifies the full fingerprint through the text rules. Additional tests check PHP nonfinite-number spelling and multipart text/content preservation. Regenerate both suites with the pinned PHP runtime.

`native-identifiers` contains 548 cases, including 96 original assertions from nine methods and all three UUID providers. It covers types, stringables, guards, syntax edges, UUID parameters and wildcard messages. Shared JSON checks replay the UUID parameter cases, typed .NET IP values are checked, and multipart tests preserve accepted identifier spelling and uploaded content. Reproduce it with `tools/fixtures.ps1 -Suite native-identifiers -Check`.

`native-urls` contains 402 cases, including all 255 original protocol and valid/invalid provider assertions. Additional cases cover native types, guards, pattern overrides, capture numbering, Unicode positions and wildcard messages. Shared helper/JSON checks replay the string cases, Unicode fingerprints cover every scalar, and multipart tests retain accepted international links and file content. Reproduce it with `tools/fixtures.ps1 -Suite native-urls -Check`.

Run `tools/fixtures.ps1 -Suite file-validation -Check` with the locked reference runtime and PHP's fileinfo extension to reproduce the file cases. `encoding-validation` and `encoding-byte-validity` reproduce the encoding data with PHP 8.4.29. `mime-extensions` regenerates the preferred-extension table; `libgnurx-source` reproduces the dependency source archive with stable ZIP metadata. [Pinned Laravel file tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationFileRuleTest.php)


Native `email` uses the shared RFC, strict, filter, Unicode filter and spoof strategies. It accepts strings and reference objects overriding `ToString()`, converting only when the rule runs; numeric/boolean values and collections fail. Uploads fail unless an explicit `EmailFileStringValue` adapter supplies trusted server text. Missing, blank-string and nullable guards apply before conversion. Configure `FileValidationOptions.EmailDnsResolver` for `email:dns`, and register named application strategies in `EmailValidators`. Both snapshot at construction; missing DNS configuration fails construction. DNS checks use application-provided responses without opening uploaded content or performing implicit network lookups.

`native-email` replays the five original syntax methods plus native type, stringable, guard and wildcard message cases. Native tests also replay the existing email syntax/spoof fixtures, including the custom-class method, and compare exact queries against the offline DNS fixture. Multipart and package consumer checks validate contact details while preserving upload content. Reproduce the native fixture with `tools/fixtures.ps1 -Suite native-email -Check`.


Native `in` compares PHP-style scalar text against the declared choices exactly. An explicit `array` rule permits a collection only when every top-level value is a listed scalar; `list` alone does not enable this mode. Nested collections fail `in`. `not_in` checks each top-level value and also compares numeric strings numerically, so `01` is excluded by `not_in:1`; nested collections do not match scalar exclusions. Stringable reference objects convert only when the rule runs. ASP.NET uploads have no Symfony server-path cast: they never match a scalar choice, and client filenames are never used as substitute values.

Choice parameters follow PHP CSV parsing, including quoted commas/newlines and doubled quotes. Empty fields inside a nonempty argument list remain empty strings; a completely empty argument list supplies one null field. Missing/blank/nullable guards, `bail`, value aliases and application replacers use the shared message pipeline with the canonical `in`/`not_in` keys.

`native-membership` contains 557 cases, including all twelve original assertions from `testValidateIn` and `testValidateNotIn`, plus native type, numeric, stringable, guard and message matrices. It also records reference CSV parameter results checked through native and JSON callbacks. Multipart and package checks verify selection errors and upload preservation. Reproduce with `tools/fixtures.ps1 -Suite native-membership -Check`.


Native `same:other` compares the value strictly with the first referenced field; a missing reference reads as null. `different:first,second` rejects equality with any supplied reference and ignores missing references. `confirmed` compares with the sibling `<field>_confirmation`; `confirmed:custom` selects an explicit reference. Wildcards bind to corresponding rows and escaped literal dots/asterisks retain their identities. Empty/null values still follow the ordinary guards, so use `required` when confirmation fields must be supplied.

Equality preserves scalar types, array key order and nested values. An integer differs from a float or numeric string. Reference objects, including uploads and stringables, compare by identity without reading streams or invoking `ToString()`. Messages use canonical rule keys; referenced labels are inserted after positional placeholders are expanded, matching Laravel.

`native-field-equality` replays all 19 original assertions from the three equality methods within 1,020 cases. It covers native type distinctions, nested collections, guards, parameters, wildcard labels and literal keys. Additional checks cover object identity, shared JSON message behavior, multipart confirmation and package consumers. Regenerate with `tools/fixtures.ps1 -Suite native-field-equality -Check`.


Native `in_array:allowed.*` searches flattened reference leaves using strict equality, retaining scalar types and upload/object identity. Nonempty nested containers flatten recursively; empty containers remain leaves. Reference wildcards search the whole reference group rather than binding to the validated row. Laravel does not unescape `in_array` parameters, so escaped dotted/asterisk references do not select protected literal keys. Values refresh on each validation run; the rule never casts stringable objects or reads upload streams.

`native-reference-membership` contains 366 cases covering the original four validation assertions and explicit message, native scalar/collection distinctions, guards, parameter errors, wildcard patterns and labels. Shared JSON tests replay the same pattern/message rows. Reproduce with `tools/fixtures.ps1 -Suite native-reference-membership -Check`.


Native `contains:reader,writer` requires a collection with every specified value among its direct members, using Laravel's loose comparison. For example, boolean true matches a nonempty choice, and numeric `1` matches `01`. `doesnt_contain:admin,owner` instead compares each scalar or stringable member's PHP-style text exactly; `01` differs from `1`, and nested collections and nonstringable objects are skipped. Neither rule inspects nested collection contents. Missing, blank-string, nullable, `sometimes` and `bail` guards retain ordinary behavior.

Stringable members convert only when the content rule evaluates them. Uploads never substitute their client filenames for a Symfony server-path cast and their streams remain untouched. Errors use `contains`/`doesnt_contain`; only the exclusion rule expands `:values`, including display aliases. Application replacers receive the original CSV parameters.

`native-array-content` replays all six original `testValidateContains` assertions within 708 cases, adding typed collections, loose/exact comparisons, stringables, nonfinite numbers, guards, CSV parameters and wildcard messages. Additional tests verify JSON scalar parity, deferred conversion, multipart responses and package consumers. Regenerate with `tools/fixtures.ps1 -Suite native-array-content -Check`.


Native `starts_with`, `ends_with`, `doesnt_start_with` and `doesnt_end_with` accept strings and numeric scalars, using PHP-style numeric text. They reject booleans, collections, uploads and stringable objects without casting them. Matching is ordinal and case-sensitive; any nonempty listed choice can match. Positive rules fail when no choice matches and negative rules pass, provided the value has an accepted type. Missing, blank and nullable guards still apply. Choice lists use CSV parsing, and error messages expand `:values` with display aliases; replacers retain null versus quoted-empty parameters.

`native-affixes` contains 631 cases, including all 26 original assertions and four explicit message checks from eight pinned methods. It adds native types, nonfinite numeric text, guards, Unicode/control characters, CSV choices and wildcard labels. Shared JSON, deferred conversion, multipart and package checks cover both APIs and upload preservation. Regenerate with `tools/fixtures.ps1 -Suite native-affixes -Check`.


Native `timezone` validates exact, case-sensitive IANA identifier strings using the embedded PHP/timelib `2026.6` catalog. `timezone:Europe` restricts a region, `timezone:all_with_bc` includes compatibility identifiers, and `timezone:per_country,ua` restricts the country. Group names and country codes are case-insensitive. Invalid groups and malformed country arguments fail at construction. Uploaded files, `TimeZoneInfo` instances, stringable objects and other nonstring values fail without conversion. Messages use the canonical `timezone` key and ordinary labels/replacers.

`native-timezones` contains 313 cases, including all 152 original assertions from fifteen Laravel methods, native types, guards and wildcard messages. It also records PHP's entire 598-identifier catalog for 261 global, regional, compatibility and country selections. A shared native/JSON check evaluates every identifier and invalid-name samples against every recorded selection. The exporter requires the runtime's timezone version to match the manifest. Multipart and package checks preserve upload content. Regenerate with `tools/fixtures.ps1 -Suite native-timezones -Check`.


Native `date` validates calendar text and numeric input with the shared date parser, and accepts `DateOnly`, `DateTime` and `DateTimeOffset` values as native dates. `date_format:Y-m-d,H:i:s` instead validates formatted text or numeric scalars against PHP-format alternatives and rejects native date objects. Both reject uploads and stringable objects without casting or reading content. General `date` treats NUL bytes as whitespace and accepts signed 64-bit Unix timestamp text such as `@0`; format validation rejects NUL bytes. A standalone `U` format accepts the full signed 64-bit second range. Other supported format tokens and calendar limits follow the [shared format API](validation.md).

Errors use `date`/`date_format`; the `:format` placeholder and default format message use the first declared alternative, while application replacers receive all alternatives. Formats containing commas must be CSV quoted. Invalid/unsupported format declarations fail at construction, matching the JSON API's configuration contract.

`native-dates` contains 286 cases, including all 25 original assertions from `testValidateDateAndFormat`. It preserves PHP date objects through typed fixture sentinels and covers native types, guards, leap days, null bytes, Unix boundaries, format alternatives, quoted commas and wildcard messages. Shared JSON checks verify the same edge cases; multipart and package checks preserve uploads. Regenerate with `tools/fixtures.ps1 -Suite native-dates -Check`.


Native `date_equals`, `before`, `before_or_equal`, `after` and `after_or_equal` compare strings, numeric values and native `DateOnly`/`DateTime`/`DateTimeOffset` instances. They use the shared date parser and its supported calendar range. Without a format, comparisons use whole-second timestamps and PHP's weak null ordering; declaring `date_format` selects full-precision comparison and the first declared format. A referenced field can declare a different format. A missing/null reference is ignored in the formatted branch, while an existing upload or invalid reference fails parsing.

Ordering-rule references bind wildcard rows and preserve escaped literal names. Laravel leaves `date_equals` references unescaped and unbound, including asterisks. A null CSV parameter remains null for `date_equals`; ordering rules convert it to an empty reference before evaluation. Missing parameters throw when the rule evaluates. Usual missing/blank/nullable/`sometimes`/`bail` guards apply first.

Configure `FileValidationOptions.Clock` and `TimeZone` for relative values such as `today` and `tomorrow`. Both snapshot at construction; each validation run reads the clock once on first date use. Native `DateTime` values with unspecified kind and `DateOnly` values use the configured timezone; offset/UTC values retain their instants. Stringable objects and uploads are never cast or read.

Date messages replace only `:date`. Valid nonzero timestamp literals use display-value aliases, while references, invalid literals and the Unix epoch use reference labels. Reference labels are inserted after positional placeholders expand. Application replacers receive bound ordering parameters and raw `date_equals` parameters, including unused arguments.

`native-date-comparisons` contains 483 cases, including all 136 original assertions from six methods under a frozen clock. It preserves native date objects and checks per-field formats, weak comparisons, null/missing references, guards, parameters, wildcard/literal paths, message aliases and epoch truthiness. Additional checks cover native clock/timezone snapshots, one clock read per run, shared JSON parity, multipart responses and package consumers. Regenerate with `tools/fixtures.ps1 -Suite native-date-comparisons -Check`.


Native `distinct` rejects duplicates across the original wildcard pattern, including nested rows. Every duplicated field receives its own error. Separate patterns use separate candidate sets, and caches reset on each `Validate` call. Nonempty terminal collections flatten past the selected scope and do not themselves become candidates; empty collections remain leaves. Top-level PHP-array cases map to numeric-keyed typed dictionaries.

The default mode uses PHP-style scalar/collection comparisons and `Equals` for other native objects. `distinct:strict` preserves scalar types and compares reference-object identity. `distinct:ignore_case` uses the pinned Unicode fold table for valid string values; other values keep the selected strict/loose mode. Malformed UTF-16 is ineligible for case folding and retains ordinary comparison behavior. Stringable candidates convert only when text comparison requires it. A nonstringable candidate encountered by case-insensitive string matching raises `InvalidOperationException`, corresponding to PHP's conversion error. Uploads never cast their client names or open streams.

`native-distinct` contains 772 cases, including 50 recorded validation/error-key assertions from both original methods, two count assertions and six explicit messages. Fixture reference markers retain shared object identity. Invalid PHP UTF-8 values use lossless surrogate escapes; the original test's two invalid byte keys use recorded ASCII aliases so their paths cross the PHP/.NET string boundary without changing grouping. A small owned file stands in for the source's `__FILE__` upload. Native matrices cover scalar types, stringables, infinities/NaN, guards, modes, scopes and messages. Additional checks verify cache refresh, deferred conversion, JSON parity, multipart responses and package consumption. Regenerate with `tools/fixtures.ps1 -Suite native-distinct -Check`.

`native-regex` contains 2,679 cases, including all ten original assertions from `testValidateRegex` and `testValidateNotRegex`. It retains whole rule-array tokens, commas, pipe alternation and malformed UTF-8 values. Matrices cover native types, delimiters, modifiers, PCRE syntax, invalid patterns, missing parameters, guard ordering and wildcard messages. Expected PHP pattern warnings are captured only during reference generation; both validation outcomes remain recorded. Additional checks cover concurrent reuse, HTTP responses, original upload bytes and native engine loading through the packaged consumer. Regenerate with `tools/fixtures.ps1 -Suite native-regex -Check` using the pinned PHP runtime.

`native-validated` contains 402 output/failure cases, including six output assertions from five original Laravel methods. It checks selection, nesting, pruning, allowed parent keys, case-sensitive rule tokens, literal paths, sparse numeric groups and native files/dates/stringables/nonfinite numbers. Matrix inputs are cloned per case to isolate Laravel object mutations; the generator captures only the known PHP upload dynamic-property deprecation while retaining the recorded output. Additional API checks verify detached containers, original upload identity, one callback execution per extraction, JSON null parents and throwing on failure. Regenerate with `tools/fixtures.ps1 -Suite native-validated -Check` and the pinned runtime.

`native-exclusions` contains 1,750 reference output/failure/parameter cases, including 78 original assertions from eight methods and three providers. It checks upload/native reference types, guards, rule order, current-data timing, pruning, literal restoration quirks and nested wildcard groups. The shared native output exporter retains each original assertion and compiles source-accurate templates. API checks verify fresh runs, original upload identity, stream position, unchanged request maps and callback timing. Regenerate with `tools/fixtures.ps1 -Suite native-exclusions -Check` and the pinned runtime.

`native-database` contains 814 reference cases, including all 16 validation assertions from four original Laravel methods, with every declared verifier-call expectation checked. The replay double checks original call arguments, counts and connection selections before recording results. Matrices cover scalar/array types, original uploads, stringables, guards, ignore IDs, connections, nested columns and wildcard parameters. PHP process-specific literal-key column hashes are normalized to stable tokens, and only the known null-ID `strtolower` deprecation is captured. API checks cover SQLite, builder/model snapshots, scoped HTTP resolution, current-data ignore references, bound messages and packaged native rules. Regenerate with `tools/fixtures.ps1 -Suite native-database -Check` using the pinned runtime.

`native-enums` contains 1,377 validation/error cases, including 32 assertions from all original enum validation/message methods and both six-row restriction-provider replays, plus 43 quoted string observations. It executes the original three string assertions, uses an Arrayable-compatible ArrayObject adapter for the Eloquent-only provider wrapper, and substitutes only the translator resolver setup. Native enum markers preserve case/type identity; pure enum descriptors map to `InstancesOnly()`. Matrices check every individual restriction, weak scalar conversions, stringables, pure enums and guards. Additional checks cover callback/builder snapshots, `IArrayable` restrictions, HTTP uploads and packaged native enum values. Regenerate with `tools/fixtures.ps1 -Suite native-enums -Check` using the pinned runtime.

`native-conditional` contains 1,269 native output/error cases, including 27 original assertions from all nine validation-integration methods across the six conditional builder test files. Its replay records boolean/callback descriptors and exact conversion traces before the PHP parser runs, without evaluating callbacks for serialization. Matrices check guards, rule ordering, shared instances, wildcard groups and stopping on the first failure. API/HTTP checks verify per-run refresh, preparation before validation, propagated exceptions and original upload bytes. Regenerate with `tools/fixtures.ps1 -Suite native-conditional -Check` using the pinned runtime.

`native-membership-builders` contains 1,987 validation/conversion-error cases and 43 string observations, including all 53 validation assertions/provider rows and all 27 string assertions from the original In/NotIn builder tests. Matrices cover quoted choices, keyed collections, weak numeric exclusion, non-finite numbers, array mode, guards and exact mutable-parameter conversion traces. Source conversion errors map to native `InvalidOperationException`; only intentional PHP array-to-string warnings are captured. API/HTTP/package checks verify deferred rendering, container snapshots, per-run refresh, choice parameters and original upload bytes. Regenerate with `tools/fixtures.ps1 -Suite native-membership-builders -Check` using the pinned runtime.

`native-scalar-builders` contains 3,152 native validation cases and 107 string observations. It executes every method in the pinned numeric, string and date builder tests, retaining their 30 validation assertions and 98 string conversions, then validates distinct observed fluent call chains against native values, uploads, guards and wildcard groups. A frozen reference clock makes relative helpers deterministic. The exporter verifies the installed builders and rule parser against their pinned hashes. API/HTTP/package checks cover construction snapshots, numeric size metadata, formatted date references, pipe expansion and retained upload bytes. Regenerate with `tools/fixtures.ps1 -Suite native-scalar-builders -Check` using the pinned runtime.

`array-builder` contains 5,117 validation/conversion-error cases, 36 validated-output cases and 77 string observations. It replays every pinned array builder method, retaining all 17 validation assertions and 17 string conversions. Matrices cover allowed keys, keyed collections, enums, scalar/array/upload values, guards, wildcard groups, count constraints and pruning. PHP non-stringable size errors map to `InvalidOperationException`; intentional array-to-string key warnings are captured. API/HTTP/package checks verify snapshots, multipart group limits, upload identity and size-message type precedence. Regenerate with `tools/fixtures.ps1 -Suite array-builder -Check` using the pinned runtime.

`native-can` contains 4,275 reference validation and Gate-argument cases, including all three original validation tests and their callback/message assertions. The replay loads hash-pinned Laravel Access sources against the locked support/contracts runtime, with a thin `resolve` shim for container lookup. It records actual Gate after-hook results and argument values across user/guest modes, allow/deny/unknown abilities, falsey filtering, native objects/uploads, guards, wildcard labels and short/full-class message precedence. PHP class message keys map to the full .NET rule type, and sparse argument indices become ordered .NET lists. API/HTTP/package checks verify policy subject identity, current-user refresh, canonical replacers, private denial details and unchanged upload bytes. Regenerate with `tools/fixtures.ps1 -Suite native-can -Check` using the pinned runtime.

`native-dimensions` contains 2,023 validation/conversion-error cases and 42 string observations. It replays all six pinned dimension-builder methods, including both original validation/message assertions and all 14 string assertions. Matrices cover real PNG/SVG uploads, guards, nullable/boolean/array/non-finite parameters, empty ratios, delimiter boundaries and exact mutable string-conversion traces. Preparation-time non-stringable conversions map to `InvalidOperationException`; malformed ratio evaluation retains the existing `ArgumentException` boundary. The original fake-file factory is represented by an opaque non-file object. The exporter records only the known PHP null-parameter deprecations and intentional array-to-string warnings, rejecting unexpected diagnostics. API/HTTP/package checks cover preparation before callbacks, per-run refresh, captured versus live policies, replacers and original upload bytes. Regenerate with `tools/fixtures.ps1 -Suite native-dimensions -Check` using the pinned runtime.

`array-key-builder` contains 1,420 validation/conversion-error cases, eight validated-output cases and 17 string observations. It replays every original array-key builder method, retaining 16 validation/message/argument-error cases and seven string conversions, including the original failed-rule parameter assertion. The .NET replay checks those failure parameters through application replacers in a separate run. Matrices cover key types and delimiters, nullable/bail/array/list/required guards, literal-key and placeholder-safe messages, mutable wildcard preparation and pruning. Only intentional array-to-string warnings are captured; process-specific message marker identifiers are normalized. API/HTTP/package checks verify collection snapshots, deferred conversion, multipart key enforcement and upload identity. Regenerate with `tools/fixtures.ps1 -Suite array-key-builder -Check` using the pinned runtime.

`native-fluent-email` contains 5,966 reference cases, including 346 observations from all 27 upstream fluent-email methods. It reuses the pinned syntax/default/spoof replay and executes both DNS methods with deterministic offline MX/null-MX responses. The existing single source/runtime disagreement remains required. Matrices cover complete additional tokens, numeric and file sizing, typed/stringable/upload values, guards, wildcard/literal labels and outer class messages. Symfony upload string casts use a deterministic server-text fixture adapter; .NET receives it through `EmailFileStringValue`. The fixture adapter keeps translator templates separate from overriding inline size messages. API/HTTP/package checks cover snapshots, native callbacks, after/conditional rules, inherited services, clock sharing, message forwarding and readable uploads. Regenerate with `tools/fixtures.ps1 -Suite native-fluent-email -Check` using the pinned runtime.
