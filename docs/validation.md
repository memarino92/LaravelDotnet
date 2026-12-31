# JSON validation

Uploaded files use the typed [FileValidator and multipart endpoint filter](file-validation.md).

`IPresenceVerifier` defines database counts used by presence validation. `SqlitePresenceVerifier` implements them using the port's query builder and an open, caller-owned SQLite write connection:

```csharp
var verifier = new SqlitePresenceVerifier(connection, transaction);
var matches = verifier.GetCount("users", "email", email,
    excludeId: currentUserId, idColumn: "id",
    extra: new Dictionary<string, object?> { ["deleted_at"] = "NULL" });
var distinctMatches = verifier.GetMultiCount("users", "id", new[] { 1, 2, 2 });
```

`GetCount` counts matching rows and optionally excludes an identifier. Null and the exact string `"NULL"` disable the exclusion; an omitted/empty identifier column uses `id`. `GetMultiCount` counts distinct matching values, so duplicates in either the input or the table do not inflate its result. Normal SQL null semantics apply to multi-value membership.

Extra conditions support equality, the exact `"NULL"` / `"NOT_NULL"` markers, and `"!value"` for inequality. An `Action<SqliteQueryBuilder>` value contributes a grouped condition; its dictionary key is ignored. Primary integer and boolean lookup values become strings, following Laravel. SQLite selectors such as `payload->number` or `payload->items[0]->name` extract JSON and cast it to text for primary presence comparisons. Extra JSON conditions retain their native SQL types.

For named connections, construct the verifier with a `Func<string?, DbConnection>` that resolves the application's write connections, and pass `connectionName` on each count call. An optional transaction resolver supplies the transaction for the selected connection. Selection is per call; the verifier has no mutable current-connection setting. It does not open, close or dispose connections or transactions. Database errors propagate.

Configure `options.PresenceVerifier` to use `exists` and `unique` in rule strings:

```csharp
var validator = new JsonValidator(new Dictionary<string, string>
{
    ["user_id"] = "required|integer|exists:users,id",
    ["email"] = "required|string|unique:users,email"
}, options => options.PresenceVerifier = new SqlitePresenceVerifier(connection, transaction));
```

`exists:users,id` requires a matching row. Arrays and objects use distinct input values and a distinct multi-count; empty containers pass without a database call. `unique:users,email` requires no matching rows. Both skip missing/blank/nullable fields according to the usual rules, and skip a field that already has an error. Missing verifier configuration throws when a database query is actually needed. Default failures use Laravel's selected-value and already-taken messages and support the custom message formatter.

Omit the column or use the exact `NULL` column marker to infer it. A wildcard field such as `users.*.email` infers `email` when its final segment is nonnumeric. Ordinary dotted fields retain their complete name, so use an explicit column for `profile.email`. A table prefix such as `tenant.users` selects connection `tenant` and table `users`; table strings identify database tables rather than .NET model class names.

`unique:users,email,42,id` ignores record 42. An ignored-ID parameter wrapped in brackets, such as `[users.*.id]`, reads the corresponding input field. Unique-rule parameters bind wildcards to the current row. Ignore values recognize case-insensitive `null`, normalize valid integer spelling, and follow Laravel's slash removal. Use trusted server-side identifiers for uniqueness exclusions. Additional `column,value` pairs start after the column for `exists`, or after the ignored ID and its column for `unique`. They support the verifier's null/inequality markers; repeated columns remain separate AND conditions. Use database constraints to enforce uniqueness when writing data.

`Validate`, `ValidateOrThrow`, `Validated`, and `Safe` also accept a per-call `IPresenceVerifier` that overrides constructor configuration. `WithJsonValidation` uses an explicitly configured verifier first; otherwise it lazily resolves `IPresenceVerifier` from the current request's services only when needed and reuses it for that validation run. Register the verifier with a suitable connection-owning service scope; no database services are resolved for skipped presence checks.

Register fluent `ExistsRule` and `UniqueRule` builders in `options.DatabaseRules`, then use their registered names alongside other rules:

```csharp
var validator = new JsonValidator(new Dictionary<string, string>
{
    ["user_id"] = "required|integer|eligible_user",
    ["email"] = "required|string|available_email"
}, options =>
{
    options.PresenceVerifier = new SqlitePresenceVerifier(connection, transaction);
    options.DatabaseRules["eligible_user"] = new ExistsRule("users", "id")
        .WhereIn("type", new[] { "member", "admin" }).WithoutTrashed();
    options.DatabaseRules["available_email"] = UniqueRule.ForModel<User>("email")
        .IgnoreModel(currentUser).Where("tenant_id", tenantId);
});
```

Builders support `Where`, `WhereNot`, `WhereNull`, `WhereNotNull`, `WhereIn`, `WhereNotIn`, grouped `Using`/`Where` callbacks, `WithoutTrashed` and `OnlyTrashed`. Array/`IArrayable` values passed to `Where` become membership constraints. Enum values use their backing values. Scalar booleans become `"1"`/`"0"`. Repeated constraints on a column are all applied. `Where("type", "NULL")` compares literal text, while `WhereNull("type")` tests SQL null; the same distinction applies to `NOT_NULL` and leading exclamation marks. `When` and `Unless` configure a builder conditionally.

`ForModel<T>` uses a parameterless model's table and preserves qualified tables such as `main.users`. Pass a connection name explicitly or use `OnConnection`; port models otherwise use caller-supplied connections. `UniqueRule.Ignore(model)` and `IgnoreModel(model)` read the model's primary-key attribute, with an optional column override. Builder ignore values follow Laravel's falsey-ID serialization behavior: zero and `"0"` become a null exclusion. Use trusted model instances or server-side IDs.

Builders, membership values and condition registrations are snapshotted when constructing the validator. Later builder/model changes do not alter that validator. `QueryCallbacks` and `QueryConditions` expose copies of the configured query contributions. `ToString()` provides Laravel's quoted scalar-condition form; callbacks and membership filters are not encoded, and qualified model-table metadata is carried by builder registration. Register builders directly to retain their complete semantics. Named builder declarations take no inline parameters and use the canonical `exists`/`unique` names for custom messages and replacers.

Configure inline messages and display labels with `JsonValidationOptions.Messages` and `Attributes`. Both are copied at construction and work with `JsonValidator` and `WithJsonValidation`:

```csharp
var validator = new JsonValidator(new Dictionary<string, string>
{
    ["people.*.name"] = "required|string"
}, options =>
{
    options.Attributes["people.*.name"] = "name";
    options.Messages["people.*.name.required"] = ":Attribute :position is required.";
});
```

Message lookup checks `attribute.rule`, then the rule name, then the attribute alone. For `size`, `min`, `max`, `between` and the four size comparisons, use a `.numeric`, `.array` or `.string` suffix for type-specific text, such as `name.size.string` or `min.numeric`. Matching patterns within a lookup use registration order. Attribute labels prefer an exact name over wildcard labels. Wildcards stay within a dot-separated segment; escape literal dots and asterisks with a backslash. Error dictionary keys retain the concrete technical path.

Templates support `:attribute`, `:Attribute`, and `:ATTRIBUTE`, plus `:input` for scalar input values. Numeric path segments provide zero-based `:index`, one-based `:position`, and English `:ordinal-position`. Use `:second-index`, `:second-position`, and the corresponding first-through-tenth forms for deeper numeric segments. Labels may include position placeholders. Case variants use invariant .NET casing.

Rule placeholders include `:min`, `:max`, `:size`, `:digits`, `:decimal`, membership/affix `:values`, and `:other` or `:value` for dependent rules and comparisons. Referenced fields use their configured labels; comparison `:value` uses the referenced value's size. Conditional unless rules use their choice list where Laravel expects `:values`. Custom rule `Fail(...)` messages pass through this formatter and can be overridden by `attribute.custom_rule`; typed enum rules use the `enum` message name. After-callback messages added directly to a message bag are application text. Messages can be supplied by your application's localization services when configuring a validator.

`options.Values` maps scalar values to display names for a concrete attribute. For example, pair `in:5,300` with:

```csharp
options.Values["type"] = new Dictionary<string, string>
{
    ["5"] = "Short",
    ["300"] = "Long"
};
options.Messages["in"] = "Choose :values.";
```

The message becomes `Choose Short, Long.` while validation still accepts the original values. Aliases apply to `:input`, membership/affix choices, and dependent condition values, including default messages where those values appear. Alias maps address concrete paths, such as `rows.0.kind`; they do not expand wildcard patterns. Escape literal dots or asterisks as with other attribute configuration. Alias keys follow scalar PHP array-key conversion: true/false use `"1"`/`"0"`, null uses `""`, and native fractional numbers use their truncated integer key; string values retain their spelling. Nested alias dictionaries are copied at construction.

`options.Replacers["rule_name"]` registers a synchronous `Func<JsonValidationMessageContext, string>`. It receives the message after attribute/input/position placeholders and takes over the rule-specific replacement step. Its return value is final; built-in rule replacements do not run afterward. Default messages also expose unexpanded rule parameters to a registered replacer. The context supplies the rule name, concrete attribute, bound parameters, owned input/value snapshots, `GetValue`, `GetDisplayableAttribute`, and `GetDisplayableValue`. For example:

```csharp
options.Replacers["min"] = context => context.Message.Replace(":min", context.Parameters[0]);
```

Replacers run only for failed rules and can be instance-method delegates from application services. Registrations are copied at construction; callback exceptions propagate, and null results are rejected. Application callback state must support the validator's intended concurrent use.

Configure execution through the second `JsonValidator` constructor argument, or the third `WithJsonValidation` argument:

```csharp
var validator = new JsonValidator(rules, options =>
{
    options.StopOnFirstFailure = true;
    options.After.Add(context =>
    {
        if (context.Input.TryGetProperty("status", out var status) && status.GetString() == "blocked")
            context.Errors.Add("status", "This status is blocked.");
    });
});
```

`StopOnFirstFailure` stops before the next field after a field fails; all applicable rules on the current field still run unless `bail` or an implicit rule failure stops them. After callbacks always run in registration order after field validation and exclusion removal, including when validation stops early or already has errors. They receive the run's mutable `MessageBag` and a detached JSON input snapshot. Callbacks can add or remove errors; the final bag determines success, thrown validation exceptions, and endpoint 422 responses. Callback exceptions propagate.

Options and callback registrations are snapshotted when constructing the validator. Each validation invocation has its own context and errors, and runs its callbacks once. Keep callbacks synchronous; use application services before validation for asynchronous work.

`options.Sometimes(attribute, rules, predicate)` appends rules only when its predicate matches. It supports several attributes through the `IEnumerable<string>` overload, and wildcard predicates run for each expanded attribute:

```csharp
var validator = new JsonValidator(new Dictionary<string, string>
{
    ["contacts.*.kind"] = "required|in:link,note"
}, options => options.Sometimes("contacts.*.value", "required|url:https", context =>
    context.Item.ValueKind == JsonValueKind.Object && context.Item.TryGetProperty("kind", out var kind) &&
    kind.ValueKind == JsonValueKind.String && kind.GetString() == "link"));
```

The predicate receives the original `Input`, the concrete `Attribute` and its `Value`, plus `Item`: the parent object for a nested field, or the current value for a terminal wildcard/root field. Missing values use `JsonValueKind.Undefined`, so a predicate can add `required` for a missing row member. These JSON views own their data and remain usable after disposal of the source document. `GetValue` reads dotted references and escaped literal names from the input.

Predicates run before field validation, in registration and expansion order, and are evaluated afresh for each invocation. Matching rules append to existing rules for that concrete attribute; a field without base rules appears in validated output only if a registration selects it. Combined fields share `bail`, nullable and numeric metadata. Dependent wildcard parameters bind to the originating pattern even when an explicit base rule addresses the same field. Conditional `distinct` checks retain the originating wildcard candidate scope. Configuration and attribute lists are snapshotted at construction. Predicate exceptions propagate and prevent field validation and after callbacks for that invocation. Guard against missing properties and unexpected JSON kinds in predicates. The `sometimes` rule token still means “skip this field if it is absent”; it is separate from conditional registration.

Register an application rule through `options.CustomRules`, then use its name in a pipe-delimited declaration:

```csharp
var validator = new JsonValidator(new Dictionary<string, string>
{
    ["name"] = "required|string|expected_name:taylor"
}, options => options.CustomRules.Add("ExpectedName", new JsonValidationRule(context =>
{
    if (context.Value.ValueKind != JsonValueKind.String ||
        context.Value.GetString() != context.Parameters[0])
        context.Fail(":attribute must match the expected name.");
})));
```

Custom rule names match without case or underscores, so `ExpectedName` and `expected_name` identify the same rule. Existing built-in rules take precedence. Parameters use CSV parsing; a completely empty parameter string produces one null field, while empty fields in a nonempty list are empty strings. Quoted commas remain inside a value. `Fail(message)` adds a message for the concrete attribute, replaces `:attribute`, and supports multiple messages. Rules can inspect `Input`, `Value`, `Attribute`, `Parameters`, and the current `Errors`. Input and value snapshots remain usable after the source document is disposed. `GetValue("profile.name")` reads a field reference and supports escaped literal dots and asterisks; missing references return `JsonValueKind.Undefined`.

Use `JsonValidationRule.Enum<T>()` to register a typed enum rule. `only` and `except` accept collections of declared enum cases:

```csharp
var validator = new JsonValidator(new Dictionary<string, string>
{
    ["status"] = "required|workflow_status"
}, options => options.CustomRules.Add("workflow_status",
    JsonValidationRule.Enum<WorkflowStatus>(only: [WorkflowStatus.Pending])));
```

Enums with `JsonStringEnumMemberName` attributes use those case-sensitive string backing values, matching the existing enum input readers. C# enums without such attributes use their numeric backing values and accept castable numeric strings. Unknown values and null fail; `nullable` skips null, and `required` controls missing/blank input. Errors use `The selected status is invalid.` with the concrete attribute name.

`EnumValidationRule<T>` also provides `Passes(value)` for native enum instances, scalar backing values and JSON values; `Only(...)` and `Except(...)` configure restrictions. A nonempty `only` list takes precedence over `except`; empty lists impose no restriction. `ToJsonRule(message)` snapshots the builder into a JSON callback and can supply a custom message with `:attribute`. Later builder changes do not affect that callback. `ToString()` produces Laravel's quoted `in` representation, preserving declared case order or the supplied `only` order and escaping CSV quotes. That string form follows the `in` rule's conversion behavior. Enum validation checks membership; use typed input readers to retrieve an enum instance from validated data.

Ordinary custom rules skip missing values, blank strings and nullable nulls. Set `implicitRule: true` on `JsonValidationRule` to run for those values; `sometimes` still skips a missing field. Set `dependent: true` when parameters are field references: wildcard references bind to the current attribute's row and retain escapes for literal names. Custom failures participate in `bail`, stop-on-first-failure, after callbacks, throwing entry points and endpoint 422 responses. Exclusions can skip them. Rule callbacks are synchronous, and exceptions propagate. Registrations are snapshotted at construction; application callback state should support the validator's intended concurrent use.

`JsonValidator.Validated(input)` validates and returns a detached `Dictionary<string, object?>` containing the fields addressed by the rules. Invalid input throws `ValidationException` with the same field errors as `Validate(input)`. Each call validates its supplied input independently.

```csharp
var validator = new JsonValidator(new Dictionary<string, string>
{
    ["users"] = "array",
    ["users.*.name"] = "required|string"
});
var values = validator.Validated(input, excludeUnvalidatedArrayKeys: true);
var firstName = Arr.Get(values, "users.0.name");
```

With `excludeUnvalidatedArrayKeys: true`, an `array` or `list` parent with expanded child rules contributes only those children. Without that option, the parent contributes its complete validated value, matching Laravel's direct validator default. A parent without child rules retains its whole value, and an explicit null parent remains null. An `array:name,email` allowlist also retains its permitted values. Missing fields are omitted; present blank strings and nullable nulls are retained.

Nested paths use dictionaries with string keys, including numeric indexes, when assembled from child rules. Sparse indexes retain their original keys. Whole values keep their JSON arrays as .NET arrays. Use `Arr.Get` for either shape. Escaped dots and asterisks in rule names remain literal keys. Returned values own their data and survive disposal of the input `JsonDocument`.

`exclude` omits a field and its descendants from validation and `Validated(...)` output. `exclude_if:type,company` does so when the referenced value matches; `exclude_unless:type,person` does so unless it matches. Conditions accept multiple CSV choices and use the same null/boolean conversion as `required_if`. A missing reference never triggers `exclude_if`; `exclude_unless:reference,null` treats a missing reference as null.

`exclude_with:reference` triggers when the first reference exists, including a null or blank value. `exclude_without:a,b` triggers when any reference is missing or empty; zero and false count as nonempty. Wildcard references bind to the corresponding row. For example, `rows.*.wheels` can use `exclude_if:rows.*.type,boat|required|integer`.

Place exclusions before rules whose errors they should prevent. Earlier failures remain errors, and `bail` or a failing required rule can stop before a later exclusion. Explicit rules run before wildcard expansions, so a parent exclusion suppresses its wildcard descendants regardless of declaration order. Excluded fields remain visible to later dependent conditions until Laravel's removal phase. Exclusions remove child values even when a parent array rule retains other unvalidated keys, and deleting a list element preserves the remaining indexes.

`WithJsonValidation` checks the bound JSON and returns field errors. Use `Validated(...)` when consuming the filtered values; the endpoint filter leaves the handler's original input intact.

`JsonValidator.Safe(input)` runs validation once and wraps the result in `LaravelDotnet.Support.ValidatedInput`. It throws the same validation exception as `Validated(...)` and accepts the same `excludeUnvalidatedArrayKeys` option. Use `Safe(input, ["name", "profile.age"])` to return only selected validated fields as a dictionary.

```csharp
var safe = validator.Safe(input, excludeUnvalidatedArrayKeys: true);
var name = safe.String("name");
var age = safe.Integer("profile.age", fallback: null, strict: true);
var selected = safe.Only("name", "profile.age");
var withSource = safe.Merge(new Dictionary<string, object?> { ["source"] = "web" });
```

`ValidatedInput` provides dotted and wildcard `Input(...)` access, `All`, `Only`, `Except`, presence/filled checks and their conditional callbacks. `All("missing")` includes that field as null; `Only("missing")` omits it. `Merge` returns a new container, replaces root values rather than recursively merging them, and renumbers numeric root keys. Indexer writes and `Remove` target literal root keys; indexer reads use dotted input lookup. `Append(value)` or a null index appends at the next numeric key, retaining the index history after removals. You can also enumerate the container or call `ToDictionary` and `ToJson`.

Typed access includes `String`/`Str`, `Boolean`, `Integer`, `Float`, `Clamp`, `Uuid`, `Ulid`, `Enum<T>`, `Enums<T>`, `Array`, and `Collect`. Scalar readers support the same strict flags and defaults as `Fluent`; enum string values use `JsonStringEnumMemberName` attributes. `File` accepts ASP.NET Core `IFormFile` values when a container is constructed from already validated application data. Containers and selected results copy nested arrays and dictionaries, and mutations do not rerun validation. Date and interval readers remain separate port work.

Use `json` for a field containing encoded JSON, such as the string `"[1,2,3]"`. The rule also accepts JSON numbers and `true` through Laravel's scalar conversion. `Str.IsJson(value)` checks JSON text directly and requires a string.

`prohibits:email_address,emails` on `email` requires both other fields to be absent or empty whenever `email` is nonempty. It works with dotted references and corresponding wildcard rows.

`required_if_accepted:consent` requires the field when `consent` passes Laravel's `accepted` rule. `required_if_declined` uses the `declined` rule. The corresponding `prohibited_if_accepted` and `prohibited_if_declined` rules require the field to be absent or empty when their condition matches.

`present_with:a,b` requires the target key when either reference exists. `missing_with:a,b` requires it to be absent in the same circumstances. Use `present_with_all` or `missing_with_all` to trigger only when every reference exists. Explicit null values count as present.

`required_with:a,b` requires a value when either reference has a nonempty value. `required_with_all` requires both references to be nonempty. `required_without` triggers when either reference is missing or empty, and `required_without_all` triggers when both are missing or empty. Zero and false count as nonempty.

`confirmed` on `password` requires a matching `password_confirmation` in the same object, including inside wildcard rows. Use `confirmed:passwordConfirmation` to specify a different confirmation field. The rule compares values with strict equality.

`same:password` requires strict equality with the named field. `different:old_code,backup_code` rejects a match with either field. Dotted names can refer to nested values. A wildcard in `same:rows.*.code` refers to the corresponding row of the field being validated.

`uuid:7` and `Str.IsUuid(value, 7)` require a version 7 UUID with the RFC variant. Versions 1 through 8 are supported. Use `uuid:0` for the nil UUID or `uuid:max` for the all-ones UUID. Version checks also accept compact hexadecimal strings and UUID URNs.

`uuid` and `Str.IsUuid(value)` check the hyphenated 8-4-4-4-12 hexadecimal UUID format. They accept upper- and lowercase digits, including the all-zero UUID.

`ulid` validates 26-character ULIDs such as `01ARZ3NDEKTSV4RRFFQ69G5FAV`. It accepts either letter case and enforces the 128-bit limit. Use `Str.IsUlid(value)` for the same check outside a validator.

`ip` accepts IPv4 and IPv6 address strings. Use `ipv4` or `ipv6` to require one family. Supply a bare address such as `127.0.0.1` or `2001:db8::1`. IPv4 uses four decimal octets, and IPv6 accepts compressed and IPv4-mapped forms.

`base64` checks for canonical standard Base64, including padding and zero bits in the unused part of the last character. For example, `YQ==` passes and `YQ` fails. Use `required|base64` to require a nonempty value.

`in_array_keys:email,phone` requires at least one of the listed keys on the object being validated. A key with a null value counts. Apply the rule to a dotted field path to check a nested object.

`array:name,username` and `array_keys:name,username` allow any subset of those keys and reject additional keys. Use `required_array_keys` alongside either rule to require specific entries. JSON array positions use their zero-based indexes.

`required_array_keys:name,email` checks that the input object contains both keys. Additional keys are allowed, and a key whose value is null counts as present. For arrays, use zero-based indexes as keys.

Laravel protects literal `.` and `*` input keys before these key rules run, so listing either key does not match it. `array_keys` messages also support `:unexpected`, `:Unexpected` and `:UNEXPECTED`. The .NET diagnostic displays readable keys rather than Laravel's private random placeholders; the reference fixture documents this normalization.

Use `decimal:2` for exactly two fractional digits, or `decimal:2,4` for an inclusive range. Send a JSON string such as `"1.20"` to preserve trailing zeros. The rule accepts signed decimal notation and enables numeric comparisons with `min`, `max`, `between`, and `size`.

`digits:4` requires exactly four ASCII digits. `min_digits:4`, `max_digits:8`, and `digits_between:4,8` set inclusive bounds. Leading zeros count in strings, so `"0012"` passes `digits:4`.

`starts_with:pre,alt` and `ends_with:.jpg,.png` accept any listed prefix or suffix. `doesnt_start_with` and `doesnt_end_with` reject a match. Comparisons are case-sensitive and apply to strings and numbers. Double-quote an alternative containing a comma.

`alpha_num` accepts Unicode letters, combining marks, and numbers. `alpha_dash` also allows the ASCII hyphen and underscore. Append `:ascii` to restrict either rule to ASCII. JSON numbers are checked using their PHP string representation.

Use `alpha` for strings made of Unicode letters and combining marks, including accented letters and scripts such as Devanagari. `alpha:ascii` restricts letters to A–Z and a–z.

The `ascii` rule accepts printable ASCII text, tab, line feed, carriage return, and the U+0010 and U+0013 control characters. Use `Str.IsAscii(text)` for the same character check outside validation. The helper treats null as an empty string.

Use `missing` when a field must be absent, including fields explicitly set to null. Use `prohibited` when the field may also contain null, a blank string, or an empty array or object. A field containing `false` or `0` fails both rules.

Use `accepted` for consent fields. It accepts `true`, `1`, and the strings `"true"`, `"1"`, `"yes"`, and `"on"`. The `declined` rule accepts `false`, `0`, and the strings `"false"`, `"0"`, `"no"`, and `"off"`. Both rules require a value, and string comparisons are case-sensitive.

`list` accepts JSON arrays. It also accepts objects whose keys, in insertion order, are consecutive decimal integers starting at zero, matching Laravel's associative JSON decoding. An empty array or object passes `list` on its own.

Use `mac_address` for six hexadecimal octets separated consistently by colons or hyphens, or three groups of four hexadecimal digits separated by dots. `01:23:45:67:89:ab` and `0123.4567.89ab` both pass.

The `hex_color` rule accepts CSS hexadecimal color strings with a leading `#` and three, four, six, or eight hexadecimal digits. For example, `#abc` and `#FF000080` both pass. Combine it with `required` to require a value.

Build membership declarations with `new InRule("draft", "published").ToString()` or `new NotInRule("admin", "root").ToString()`. Constructors also accept a single enumerable, dictionary (values only), `Collection`, or `IArrayable`. They snapshot values and quote commas, double quotes, and newlines using Laravel's rule format. Enums follow the existing backing-value convention: numeric by default, or string names declared with `JsonStringEnumMemberName`. Inclusion keeps exact scalar spelling; exclusion retains the existing PHP-style numeric equality. These declarations compose with `"required|" + rule`; values containing pipe characters require a custom rule because the JSON declaration API uses pipe separators. [Laravel membership builder tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationInRuleTest.php)

`RequiredIfRule`, `ProhibitedIfRule`, and `ExcludeIfRule` accept a boolean or `Func<bool>` and emit `required`, `prohibited`, or `exclude` when true, otherwise an empty declaration. For example, `"string|" + new RequiredIfRule(() => needsName)` evaluates the condition while building that string. Callbacks run on each conversion to a string, and the constructed validator retains the resulting declaration; use `options.Sometimes` for conditions that inspect each validation input. `RequiredIfRule` also accepts nullable booleans, treating null as false. Null callback delegates are rejected, and callback exceptions propagate. Exclusion removes the field from validated output. [Laravel conditional builder tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationRequiredIfTest.php)

`RequiredUnlessRule`, `ProhibitedUnlessRule`, and `ExcludeUnlessRule` emit those same declarations when the condition is false. `new RequiredUnlessRule((bool?)null)` emits `required`; null means a false condition for both required builders. The inverse builders use the same conversion timing and callback guards as the `If` variants. [Laravel inverse conditional builder tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationRequiredUnlessRuleTest.php)

`current_password`, `Rule.CurrentPassword()` and `CurrentPasswordValidationRule` check the selected guard's current user through `ICurrentPasswordVerifier`. Use async validation APIs and configure `CurrentPasswordVerifier` in either validator's options, or register a scoped implementation for endpoint resolution. The verifier receives the original value and optional guard name. Missing, blank, nullable and sometimes guards skip it as Laravel does; validation failures use “The password is incorrect.” and the `current_password` message key.

For ASP.NET Core authentication and Identity, register the adapter and an existing provider:

```csharp
services.AddLaravelCurrentPasswordValidation();
services.AddScoped<IUserPasswordVerifier>(provider =>
    provider.GetRequiredService<IdentityCredentialProvider<ApplicationUser>>());
// Register IdentityCredentialProvider<ApplicationUser> with its Identity stores as usual.
```

`AuthenticationCurrentPasswordVerifier` uses `AuthenticationManager` and the selected guard, including `ShouldUse` and the default ASP.NET authentication scheme. Named/keyed `IUserPasswordVerifier` services take precedence over the unkeyed default; register keyed providers for guards backed by different user stores. Guests fail without password verification. Both `IdentityCredentialProvider<TUser>` and `EloquentCredentialProvider<T>` implement `IUserPasswordVerifier`, looking up the current principal's identifier and checking its stored hash. Successful checks, including hashes that need an upgrade, do not rehash, save, sign in, regenerate principals or replace the request user. The adapter converts scalar values to password text and rejects other native values. Cancellation propagates to provider operations. The `current-password` fixture executes all four original upstream observations and 1,560 guard, rule-shape, presence and value scenarios. [Laravel current-password test](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationValidatorTest.php#L1365)

Both validators provide `ValidateAsync`, `ValidatedAsync`, `SafeAsync` and `ValidateOrThrowAsync`, including per-call database verifier overloads. Use `JsonValidationRule.Async` for service-backed checks:

```csharp
var validator = new JsonValidator(new Dictionary<string, string>
{
    ["account"] = "bail|required|account_available"
}, options => options.CustomRules["account_available"] =
    JsonValidationRule.Async(async (context, cancellationToken) =>
    {
        if (!await accounts.IsAvailableAsync(context.Value.GetString()!, cancellationToken))
            context.Fail("The :attribute is unavailable.");
    }));
var errors = await validator.ValidateAsync(input, cancellationToken);
```

Rules await sequentially in Laravel's field/rule order. Bail, global stopping, nullable/missing/sometimes guards, dependent parameters, exclusions and nested alternatives retain the same behavior. Native file, email and password policies can contain async additional rules. Async validation keeps per-run error state separate and preserves upload objects and caller-owned streams. Keep the supplied input and its `JsonDocument`, when applicable, valid until the operation completes.

Synchronous APIs reject an async rule without starting that rule's callback. Use async APIs even when the callback might complete synchronously. `After` callbacks run first, followed by awaited `AfterAsync` callbacks in registration order; both run after ordinary validation failures. Cancellation and callback exceptions propagate and stop further rules/hooks. `WithJsonValidation` and `WithFileValidation` await validation before invoking handlers and pass `RequestAborted` to callbacks. The async execution path also replays the existing 637 per-item and 2,602 builder reference scenarios through native and JSON validation.

`Rule` supplies Laravel-style factories for simple declarations, conditional and field-list builders, and scalar policies:

```csharp
var rules = new Dictionary<string, object[]>
{
    ["link"] = [Rule.Required(), Rule.Url().Protocols("https")],
    ["address"] = [Rule.Ip().Version(6)],
    ["id"] = [Rule.Uuid().Version(4)],
    ["zone"] = [Rule.Timezone(new[] { "per_country", "US" })],
    ["code"] = [Rule.Regex("/^(foo|bar)$/i"), Rule.NotRegex("/forbidden/")],
    ["ready"] = [Rule.Boolean(strict: true)],
    ["terms"] = [Rule.AcceptedIf("mode", "publish,now")]
};
var validator = new JsonValidator(rules);
```

Simple factories return strings: `Accepted`, `ActiveUrl`, `Base64`, `Bail`, `Boolean`, `Declined`, `Exclude`, `Filled`, `HexColor`, `Json`, `List`, `MacAddress`, `Missing`, `Nullable`, `Present`, `Prohibited`, `Required`, `Sometimes` and `Ulid`. `Boolean()` accepts Laravel's boolean-compatible values; `Boolean(strict: true)` accepts only native/JSON booleans. `IpAddressValidationRule.Version` accepts 4 or 6 and rejects unsupported versions. `UuidValidationRule.Version` preserves integer or string version parameters, including zero, `nil` and `max`. `UrlValidationRule.Protocols` replaces and captures its protocol list. `TimezoneValidationRule` accepts parameter lists; the `Rule.Timezone` factory accepts one optional collection, with null selecting the default group.

`Rule.Regex` and `Rule.NotRegex` return `PcreRegexValidationRule`, which keeps the complete PHP-delimited pattern as one rule, including alternation pipes and commas. It uses the existing PCRE2 backend. The separate `RegexValidationRule` API continues to accept .NET regular expressions. Scalar builders work in direct declarations, arrays, conditions and per-item factories. The `scalar-rule-factories` fixture replays the original simple-factory and strict-boolean methods, then compares scalar builder arrays, strings, validation errors and native validated output against the pinned PHP runtime.

`Rule` also exposes the remaining methods declared by the pinned Laravel factory: `Array`, `ArrayKeys`, `In`, `NotIn`, `Contains`, `DoesntContain`, `Date`/`DateTime`, `Email`, `File`, `ImageFile`, `Dimensions`, `String`, `Numeric`, `Enum<T>`, `Exists`, `Unique`, `Can`, conditional factories and compilation helpers. `Contains` requires every choice in an array; `DoesntContain` rejects any listed choice. Their quoted legacy declarations preserve the upstream string, enum and CSV conversion behavior.

`Rule.Can(gate, ability, arguments)` uses an explicit `Gate`, with string or named-enum abilities. `Rule.Enum<T>()` supplies the enum type generically. `Rule.Exists<TModel>()` and `Rule.Unique<TModel>()` use model table/connection metadata; string table overloads are also available. `Rule.ImageFile(allowSvg: true)` returns an image-configured file policy. `Rule.AnyOf` accepts string alternatives, scalar rule arrays or keyed field maps, retaining callbacks and native builders in mixed alternatives. `Rule.RequiredIf`/`RequiredUnless`, `ProhibitedIf`/`ProhibitedUnless` and `ExcludeIf`/`ExcludeUnless` accept boolean or callback conditions. `Rule.When`/`Unless` select matching/fallback declarations from a boolean or data predicate; `Rule.ForEach` produces per-item declarations.

`Rule.Compile(attribute, rules, data)` compiles relative fields and wildcard rules against optional flattened data, returning `CompiledValidationRules.Rules` and `ImplicitAttributes` as read-only maps/lists. It uses the same parser as per-item validation, including callback argument scopes, conditional filtering and parameter arrays. Use original schemas when constructing validators so the execution engine carries wildcard associations itself. Compilation results support inspection and tooling; extracting only their concrete rule map discards the separate association metadata.

The `rule-factories` fixture inventories all 81 methods declared in the pinned `Rule.php`, replays all nine original collection-content test methods and their inline providers, and records 18 string observations, 1,838 validation scenarios and 90 public compilation scenarios. Constructor factories are also exercised by the existing authorization, database, enum, array, dimensions, scalar, conditional, email and file reference suites. [Laravel Rule factory](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Validation/Rule.php)

Parameterized builders keep their rule name and parameters in `IParameterizedValidationRule.ToArray()`. Both validators consume that array directly, including inside `ConditionalValidationRules` and per-item factories. Commas, quotes, backslashes and pipe characters in field names or comparison values remain literal; `ToString()` supplies Laravel's legacy display form.

```csharp
var validator = new JsonValidator(new Dictionary<string, object[]>
{
    ["terms"] = [new AcceptedIfValidationRule("mode", "publish,now")],
    ["email"] = [new RequiredWithValidationRule("name", "phone")],
    ["password"] = [new ConfirmedValidationRule().CustomField("repeat_password")],
    ["items.*"] = [new DistinctValidationRule().Strict().IgnoreCase()]
});
```

Conditional value builders are `AcceptedIfValidationRule`, `DeclinedIfValidationRule`, `MissingIfValidationRule`, `MissingUnlessValidationRule`, `PresentIfValidationRule` and `PresentUnlessValidationRule`. They accept a referenced field and scalar values or a collection. Boolean, null and numeric values retain each upstream builder's conversion semantics. These field-dependent rules complement the existing boolean/callback `RequiredIfRule` family.

Field-list builders cover `ExcludeWithout`, `InArrayKeys`, `MissingWith`, `MissingWithAll`, `PresentWith`, `PresentWithAll`, `Prohibits`, `RequiredArrayKeys`, `RequiredWith`, `RequiredWithAll`, `RequiredWithout` and `RequiredWithoutAll`; append `ValidationRule` to each name. Pass positional fields or one collection; associative collections contribute their values. Single-field builders cover `ExcludeWith`, `InArray`, `ProhibitedIfAccepted`, `ProhibitedIfDeclined`, `RequiredIfAccepted` and `RequiredIfDeclined` with the same suffix. Builder state and parameter containers are captured when constructing a validator, so later changes do not alter that validator's rules. Application rules may implement `IParameterizedValidationRule` directly without a string serializer.

The `parameterized-rule-builders` reference fixture executes all 14 original test methods, including all 48 provider rows for each of two parameterized tests, from the pinned [Laravel builder tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationRuleBuilderMethodTest.php). It records 210 builder and 89 parser observations plus 2,602 validation scenarios. Additional matrices compare conditional activation, field and key lists, exclusions and native validated output against PHP; validation errors are checked through both native and JSON input pipelines.

`ForEachValidationRule` compiles rules for each concrete wildcard match before validation starts. Mixed schemas use `IReadOnlyDictionary<string, object?>` with either `JsonValidator` or `FileValidator`, and the same map works with `WithJsonValidation` / `WithFileValidation`:

```csharp
var validator = new JsonValidator(new Dictionary<string, object?>
{
    ["items.*"] = new ForEachValidationRule(context =>
        new Dictionary<string, object?>
        {
            ["discounts.*.id"] = "distinct",
            ["discounts.*.percent"] = "numeric|min:0|max:100"
        })
});
```

A factory can return a pipe-delimited declaration, a rule array, a relative field map, another factory, or `ConditionalValidationRules`. Nested `distinct` groups remain scoped to their parent item. The context exposes `Value`, the concrete `Attribute`, wildcard-scoped gathered `Data` (flattened entries plus matched values), and the containing `Context`. Nonwildcard compilation receives the full input as its context. Attribute names are strings in .NET, including PHP's synthetic numeric parser keys. Containers are detached for callbacks while native leaves such as uploads retain identity. Literal dot/star names retain Laravel-style protected tokens during compilation; only their nondeterministic nonce is normalized in reference data. Native objects stay opaque: validation does not serialize model navigation properties or synthesize per-item fields below an upload.

Factories run before missing/nullable guards, bail and stop-on-first-failure, and refresh on every validation call or request. Returned fields merge in Laravel's insertion order. Native policies, configured services and typed uploads remain available to generated rules. `ConditionalValidationRules` accepts a boolean or `Func<IReadOnlyDictionary<string, object?>, bool>` plus matching and fallback rules; top-level conditions see the input, while conditions returned by factories see their gathered compilation scope. Configuration and ordinary builder state snapshot at registration; application delegates stay live.

Declare a factory directly as the map value. Array-wrapping it deliberately reproduces Laravel's parser behavior: its callback can receive synthetic attribute `"0"`, and a returned list becomes an array-form rule (first entry is the rule name, remaining entries are parameters), rather than multiple independent constraints. Native string-rule arrays accept this form when a compilation factory is present. Invalid generated constraints propagate during input-bound compilation.

The `for-each-validation` fixture executes all 12 pinned upstream methods and adds a matrix of direct/wrapped factories, declarations, shapes, nested callbacks, conditions, empty/null values and sparse/empty keys: 637 reference cases. Tests compare callback order and arguments, ordered compiled rules, implicit distinct groups and exact native/representable-JSON errors. The PHP oracle records and checks its known undefined-key/null-parser diagnostics; .NET represents the resulting empty rules without emitting PHP notices. Regenerate with `tools/fixtures.ps1 -Suite for-each-validation -Check` using the pinned runtime. [Laravel per-item tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationForEachTest.php)

`AnyOfValidationRule` accepts a field when any complete alternative passes. Add scalar declarations in the constructor and object shapes with `Or`:

```csharp
var identifier = new AnyOfValidationRule("integer", "uuid:4");
var payload = new AnyOfValidationRule("required|string|min:10")
    .Or(new Dictionary<string, string> { ["year"] = "required|integer" });
var validator = new JsonValidator(new Dictionary<string, string>
{
    ["identifier"] = "required|identifier_choice",
    ["persons.*.birth"] = "required|birth_choice"
}, options =>
{
    options.CustomRules["identifier_choice"] = identifier.ToJsonRule();
    options.CustomRules["birth_choice"] = payload.ToJsonRule();
});
```

Each alternative gets an independent validator and stops at the first success. Plain rules inspect the entire value; keyed shape rules inspect an associative object. A numeric list or scalar is wrapped at key `0`, matching Laravel's branch data layout. No alternatives means failure. The outer rule remains nonimplicit: declare `required` on the outer field to reject missing or blank input. Branch failures produce one outer message (`The :attribute field is invalid.`), customizable under `attribute.any_of`. Native declarations also accept the full CLR rule class name. `ToJsonRule` snapshots alternatives; its optional configuration callback runs once per alternative and supplies branch custom rules, presence verifiers, messages, after callbacks and conditional checks. Exclusions inside a branch do not alter outer validated data. [Laravel alternative rule tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationAnyOfRuleTest.php)

Native `FileValidator` declarations accept `AnyOfValidationRule` directly. Use `.Or("file", "extensions:txt")` for one ordered array of complete rule tokens; pipes inside a token such as `regex:/^[a-z|]+$/` stay intact. Use `.Or(new Dictionary<string, object[]> { ["photo"] = ["required", new AnyOfValidationRule("file", "string")] })` for nested object policies. Additional arrays accept callback, fluent scalar, database and native policy objects. Builder state snapshots when converted or registered, while callback delegates remain live. Native branches inherit parent messages, attributes, adapters, per-call database verifiers and the shared clock, with explicit branch options taking precedence. Their validation data contains only the branch value or shape, so a sibling field outside it is unavailable to dependent rules. JSON-only child validators receive their explicit branch configuration.

The `native-any-of` fixture replays 42 observations from all eight pinned upstream methods without substituting the email alternatives, plus native scalar/container/upload values, presence guards, regex pipes, nested policies, exclusions and class/literal-label messages: 1,149 cases total. API, multipart and package checks cover snapshots, callbacks, after hooks, independent data, verifier inheritance and readable uploads. Regenerate with `tools/fixtures.ps1 -Suite native-any-of -Check` using the pinned PHP runtime.

Register authorization validation with `options.CustomRules["allowed_company"] = new CanValidationRule(gate, "update-company", typeof(Company), model).ToJsonRule()`, then declare `"required|allowed_company"` on the submitted field. The existing `Gate` resolves its current user, abilities, policies and guest permissions for each check. Configured arguments precede the submitted value; Laravel's PHP-falsey argument filtering removes null, false, zero, `"0"`, empty strings and empty containers before calling the gate. JSON values are converted to ordinary .NET scalars, arrays or dictionaries. Denial produces `The :attribute field contains an unauthorized value.`, customizable under `attribute.can`, with no policy detail included. This rule is nonimplicit and respects missing/blank/nullable behavior. Supply a gate with the appropriate request lifetime when it captures request services. [Laravel authorization validation tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationRuleCanTest.php)

Native validation also accepts `CanValidationRule` directly, preserving the original model, date or upload subject for Gate and typed policies. Registered callbacks preserve those subjects as well. Native messages retain Laravel's distinction between short field aliases and full rule-class keys for uploads; see [authorization rule objects](file-validation.md#authorization-rule-objects).

For regular expressions, register `options.CustomRules["product_code"] = new RegexValidationRule(@"^[A-Z]{2},[0-9]+$").ToJsonRule()` and declare `"required|product_code"`. Pass `negate: true` for `not_regex` behavior. Strings and numeric scalars are accepted; other types fail both polarities. Commas and pipe alternation remain part of the pattern because it is supplied through the typed API. The default failure is `The :attribute field format is invalid.`, customizable under `attribute.regex` or `attribute.not_regex`.

Patterns use .NET regex syntax without PHP delimiters or trailing modifiers; use `RegexOptions` for options. The string constructor defaults to invariant culture and a one-second timeout. A supplied `Regex` instance retains its own options and timeout. Invalid patterns throw during construction, and matching timeouts fail validation for either polarity. .NET operates on UTF-16 and differs from PCRE in Unicode and advanced pattern features; PHP `regex:/.../` declarations and PCRE byte-encoding behavior are not supported by this API. [Laravel regex tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationValidatorTest.php#L6662)

Use `PasswordValidationRule.Min(8).Max(128).MixedCase().Letters().Numbers().Symbols().ToJsonRule()` as a registered custom rule. Declare `required` separately or use `PasswordValidationRule.Required()` to include presence validation. The default constructor minimum is eight, and minimums below one become one. `When` and `Unless` configure policies conditionally. Policies snapshot when converted to JSON rules and report all failures in Laravel's order: string/length checks, mixed case, letters, symbols, then numbers. Length counts Unicode code points; character requirements use Unicode categories, so numbers include non-ASCII numeric characters and symbols include punctuation and separators. Mixed case requires lowercase and uppercase letters within the same LF-delimited line.

Customize internal messages through `ToJsonRule(options => options.Messages["password.symbols"] = "Add a symbol to :attribute.")`; `min.string`, `max.string` and `string` can also be customized there. Parent messages and attribute labels are inherited under the underlying constraint keys. Missing optional fields pass, and nullable blank values skip the policy; without nullable, character requirements can reject empty strings. Compromise checks use an explicit application verifier, described below; a built-in breach-service transport is not included. [Laravel password policy tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationPasswordRuleTest.php)

`NumericValidationRule` and `StringValidationRule` compose ordinary declarations. For example, `new NumericValidationRule(strict: true).Between(10, 100).MultipleOf(5).ToString()` emits `numeric:strict|between:10,100|multiple_of:5`, and `new StringValidationRule().Min(3).Max(255).Alpha().Uppercase().ToString()` emits `string|min:3|max:255|alpha|uppercase`. Compose either with `required` when needed. Both preserve constraint order, remove identical declarations and support `When`/`Unless`.

Numeric builders include `Decimal`, `Integer`, `Digits`, `DigitsBetween`, `MinDigits`, `MaxDigits`, `Exactly`, `Min`, `Max`, `Between`, `MultipleOf`, `Same`, `Different`, and the four ordered comparison methods. Numeric limits accept .NET generic numeric types, including decimals without conversion to double. Binary floating-point bounds use PHP's numeric text precision and exponent formatting. `Digits`, `DigitsBetween` and `Exactly` add `integer`, matching Laravel; minimum/maximum digit constraints do not. String builders include alphabetic/alphanumeric/dash checks with optional ASCII mode, `Ascii`, `Lowercase`, `Uppercase`, length bounds and positive/negative prefix/suffix methods. Prefix/suffix arguments retain Laravel's comma-joined serialization and the pipe-separated declaration limitations. Validation and configuration errors occur when the resulting declaration is compiled. `NumericValidationRule`, `StringValidationRule` and `DateValidationRule` also work directly in native declaration arrays and fluent file policies; see [fluent scalar rule objects](file-validation.md#fluent-scalar-rule-objects). [Laravel numeric builder tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationNumericRuleTest.php), [string builder tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationStringRuleTest.php)

`timezone` accepts current timezone identifiers such as `UTC`, `Africa/Windhoek` and `Europe/Kyiv`. Identifier matching is case-sensitive. Use `timezone:Europe` (or Africa, America, Antarctica, Arctic, Asia, Atlantic, Australia, Indian, Pacific, UTC) to restrict a region, `timezone:all_with_bc` to include historical aliases such as `GMT` and `Europe/Kiev`, or `timezone:per_country,UA` to restrict country metadata. Group names and country codes are case-insensitive; invalid groups or missing/non-two-character country parameters are rejected at construction. Unknown two-character countries simply have no matches. Non-string values fail, and ordinary presence/nullable rules apply. The default message is `The :attribute field must be a valid timezone.` [Laravel timezone cases](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationValidatorTest.php#L6146)

The 598-identifier catalog is pinned to timelib's database version 2026.6, making results independent of Windows/Linux timezone names and host database updates. It validates identifiers rather than converting dates or offsets. Regenerate/check catalog data and all 152 upstream timezone scenarios using `tools/fixtures.ps1 -Suite timezone-identifiers` and `-Suite timezone-validation` (add `-Check` for comparison). Both exporters use Python and verify pinned source hashes; the distributable includes the timelib MIT notice.

`date_format:Y-m-d` validates PHP-style date formatting, including calendar validity and PHP's loose formatting round-trip comparison. Supply multiple alternatives as `date_format:Y-m-d H:i:s,H:i:s`; quote a format containing a comma, such as `date_format:"D, d M Y"`. Escape literal letters with a backslash (`Y-m-d\TH:i:sP`). Missing date components start at the Unix epoch's date, while missing time components start at midnight, so `Y-m` uses day one. Two-digit years use PHP's 1970–2069 window. Strings and numeric scalars are supported, and ordinary presence/nullable rules apply. The failure message and `:format` placeholder use the first alternative; application replacers receive every declared format. [Laravel date-format tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationValidatorTest.php#L6727)

Supported tokens are `Y y X x U z S m n d j H G h g i s u v a A M F D l e T O P p`, with escaped literals and ordinary punctuation. Named zones and uppercase abbreviations use the pinned timelib catalog; `O` and `P` validate offset spelling. Formats support one timezone token and calendar years 1–9999. A standalone `U` format supports the full signed 64-bit Unix-second range. Other PHP tokens and parsing-control characters are rejected at construction. Named-zone DST normalization is not yet implemented; named-zone offset calculations use the host timezone rules. General date parsing and comparisons are described below.

`LaravelDotnet.Validation.JsonValidator` takes a dictionary of field names and Laravel rule strings. Build the validator once and call `Validate(JsonElement)` with each JSON object or array. The result is a fresh message bag. Field names support dotted paths, wildcard segments such as `people.*.name`, and escaped literal dots and asterisks.

```csharp
var validator = new JsonValidator(new Dictionary<string, string>
{
    ["people"] = "required|array",
    ["people.*.name"] = "required|string",
    ["notify"] = "sometimes|boolean:strict"
});
var errors = validator.Validate(input);
```

For a JSON endpoint, attach the rules with `WithJsonValidation`. The handler receives the already-bound JSON after validation succeeds. Invalid fields produce HTTP 422 with a summary in `message` and per-field messages in `errors`.

```csharp
app.MapLaravelPost("/orders", (JsonElement input) => Results.Ok(input.GetProperty("name")))
    .WithJsonValidation(new Dictionary<string, string> { ["name"] = "required|string" });
```

The current rules are `required`, `present`, `filled`, `string`, `array`, `boolean` (also `bool`), `boolean:strict`, `integer` (also `int`), and `numeric`. Both numeric rules accept a `:strict` modifier. With `min`, `max`, `size`, and inclusive `between`, a numeric rule compares the value, a list or map is measured by item count, and text is measured in Unicode code points. Use `sometimes`, `nullable`, and `bail` to control when rules run. Rule declarations are checked when the validator is constructed. [Laravel validation tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationValidatorTest.php)

`LaravelDotnet.Support.MessageBag` groups messages by field. `errors.Add("users.0.email", "Enter an email address.")` records a message. `errors.First("users.*.email")` returns the first match and `errors.Match("users.*.email")` retains the matching field names. Pass a format such as `":key: :message"` for display. `ToDictionary()` and `ToJson()` return the raw grouped messages.

Use `validator.ValidateOrThrow(input)` when validation happens inside a service or handler and should throw on errors. It leaves the existing `Validate(input)` message-bag API unchanged and returns no filtered data. Construct `ValidationException` from a `MessageBag`, or use `WithMessages` with dictionaries of string or string-array messages. Exceptions snapshot their errors and use the same English summary as endpoint validation: first message plus the remaining-error count. Fluent `WithStatus`, `WithErrorBag`, and `WithRedirectTo` configure rendering; an optional constructor `IResult` overrides it entirely. [Laravel validation-exception tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationExceptionTest.php)

With `AddLaravelExceptionHandling` and ASP.NET exception middleware registered, JSON requests receive the `message` / `errors` envelope with status 422 by default. HTML requests with an active session redirect to the exception's destination, the referrer, the previous session URL, or the application root. They flash old input and a named error bag; a string `_error_bag` request input overrides the exception's bag. The default old-input exclusions are `current_password`, `password`, and `password_confirmation`; add fields through `LaravelExceptionHandlingOptions.DontFlash`. Register `UseLaravelSession` before `UseExceptionHandler` to keep the session available during rendering. Without an active session, validation falls back to the JSON envelope. [Laravel validation rendering](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Foundation/Exceptions/Handler.php#L872)

Read flashed errors using `context.LaravelSession().GetErrors("profile")`, which returns a message bag, or write them with `FlashErrors(messages, "profile")`. Named bags share the flashed `errors` session entry. Errors and old input survive the next request and are then aged out. `WithJsonValidation` continues returning its own 422 response and does not require exception middleware.

Use `url` to check Laravel URL syntax and its pinned default protocol allowlist. `url:https` restricts a value to HTTPS, and `url:https,foo` allows a custom `foo://` scheme alongside HTTPS. Protocol overrides are case-insensitive pattern fragments as in Laravel, evaluated with .NET regex syntax and a bounded matching budget. For example, `url:f.*` permits a matching custom scheme. Anchors, lookarounds and capture numbering retain the original URL context; invalid or unsupported expressions fail validation. `Str.IsUrl(value, protocols)` exposes the same check outside validation and rejects non-string values. Localhost/single-label hosts, international domain names, bracketed IPv6, encoded credentials, paths, queries and fragments follow Laravel's syntax. This is a syntax check and performs no DNS lookup. [Laravel URL providers and protocol tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationValidatorTest.php#L5162)

The URL implementation adapts Laravel's Symfony-derived pattern, uses a non-backtracking expression for URL structure and the .NET IP parser. BMP and supplementary character categories and ASCII case equivalents come from the pinned PCRE observations, avoiding host Unicode differences. Default protocols and valid/invalid URL cases are exported deterministically from source files whose hashes are pinned in `tools/upstream.json`. Regenerate or check them with `tools/fixtures.ps1 -Suite url-protocols` and `-Suite url-validation` (add `-Check` for comparison); these two suites use Python 3 and require no PHP runtime. [Laravel URL helper](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Support/Str.php#L631)

`in:open,pending` requires an exact, case-sensitive match after Laravel's scalar-to-string conversion. Numeric `1` and boolean `true` therefore match `1`, while the string `01` does not. Combine `array|in:reader,editor` to validate every value in an array or JSON object; without `array`, a container fails `in`. Nested containers fail whole-array allowed-value checks. Empty containers pass membership itself, so combine with `required` when emptiness should fail. Double-quote CSV choices that contain commas, quotes or newlines. [Laravel allowed-value tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationValidatorTest.php#L4498)

`not_in:blocked,disabled` rejects any matching scalar or direct container value. Following the pinned implementation, forbidden values compare equal either as exact strings or as equivalent numeric strings: `1`, `01` and `1e0` match one another for exclusion. Nested containers are not compared as scalar values. Both rules report `The selected <attribute> is invalid.` and work with wildcard fields, nullable and optional-field behavior. Empty CSV fields within a nonempty parameter list are string choices; only a completely empty parameter string produces a null field. [Laravel forbidden-value comparison](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Validation/Concerns/ValidatesAttributes.php#L2379)

Apply `distinct` to wildcard fields such as `contacts.*.id` to reject duplicate values across the original wildcard pattern. Every duplicate occurrence receives its concrete field error. Nested wildcards compare the full matching set across parent rows; separate patterns keep separate candidate sets. Candidates follow Laravel's flattened-data behavior, so nonempty containers at the terminal path are not themselves leaf candidates. Candidate caches are scoped to each `Validate` call, allowing safe validator reuse. [Laravel distinct cases](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationValidatorTest.php#L4544)

Default distinctness uses PHP-style loose equality, so numeric strings may match numbers and truthy values may match `true`. `distinct:strict` preserves types, including integer versus floating-point JSON representations. `distinct:ignore_case` compares string values case-insensitively using Unicode-aware matching while non-string values retain the ordinary strict/loose mode. Supplementary Unicode case pairs are supported. Large overflowing numeric strings retain PHP's textual fallback rather than becoming equal merely because both convert to the same floating-point value; that shared comparison correction also applies to `not_in`. [PHP numeric-string comparison behavior](https://raw.githubusercontent.com/php/php-src/php-8.4.0/Zend/zend_operators.c#L3113)

`in_array:allowed.*.id` requires a field's value to exist at a matching reference path in the same input. For example, apply it to `selected.*` to validate selected identifiers against the identifiers in `allowed`. The pinned Laravel implementation always uses strict equality: numeric `1`, string `"1"`, floating-point `1.0`, and boolean `true` remain distinct. The rule requires a reference parameter and follows the usual missing/nullable field behavior. [Laravel cross-field membership tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationValidatorTest.php#L2389)

References match flattened leaf paths under their leading explicit prefix. Their `*` wildcard can span nested descendant paths, matching Laravel's `Str::is` behavior; it does not bind to the current row's wildcard index. Use `allowed.*` for values inside a container, because a nonempty container itself is not a flattened leaf. Literal dots and asterisks may be escaped in reference keys. Empty containers remain leaves, and comparisons preserve their PHP-array representation. [Laravel reference extraction](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Validation/Concerns/ValidatesAttributes.php#L1949)

Value-dependent rules include `required_if:other,value,...`, `required_unless`, `prohibited_if`, `prohibited_unless`, `present_if`, `present_unless`, `missing_if`, `missing_unless`, `accepted_if` and `declined_if`. If-rules apply when a reference matches any listed value; unless-rules apply when none match. Required checks reject empty values, present checks allow null/empty values but require the key, missing checks require the key to be absent, and prohibited checks allow absent/empty values. Conditional acceptance/decline use the existing `accepted` / `declined` values. [Laravel required/prohibited condition tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationValidatorTest.php#L1855)

Conditions use Laravel's dependent-value conversion: actual booleans compare strictly after converting literal `true` / `false` parameters; a reference declared with `boolean` also enables that conversion. Null references recognize case-insensitive `null` parameters and compare strictly. Other values use PHP-style loose comparison. A missing reference skips `required_if`, while the other rules evaluate it as null. Wildcard references bind to the current row. For example, apply `required_if:items.*.kind,person` to `items.*.name`. Named references may use escaped literal dots or asterisks. Missing/nullable/sometimes handling remains consistent with implicit required/presence rules. [Laravel dependent parameter handling](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Validation/Concerns/ValidatesAttributes.php#L2874)

Conditional messages display the resolved reference path and actual matching value. Required/prohibited unless-messages display the configured choice list; present/missing unless-messages use the first configured value, following Laravel's message replacers. Null is displayed as `empty`, and containers as `array`. Each validation run owns its input state and comparison caches, so validators can be reused across requests.

`gt:other`, `gte:other`, `lt:other` and `lte:other` compare a field with another field. Numeric values and numeric strings use exact decimal comparison; other compatible strings use Unicode character length and containers use entry counts. JSON objects and arrays share PHP's array type for this purpose. Incompatible types fail. Wildcard references bind to the current row, such as `items.*.maximum` with `gte:items.*.minimum`. Numeric comparisons permit mixed numeric representations without rounding decimal strings through floating point. [Laravel size-comparison cases](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationValidatorTest.php#L2528)

A numeric parameter, such as `gt:10`, is a literal threshold only when its lookup is null/missing and the value is numeric. An existing non-null field named `10` prevents that literal fallback, matching Laravel. Numeric thresholds do not supply array-count or string-length bounds; use `min`, `max`, `size` or `between` for those. Comparison rules use numeric sizing for numeric values during that rule, then reset the inferred classification before the next rule. Declare `numeric` explicitly to keep later size rules numeric. The JSON API measures JSON values; uploaded-file size comparisons require a file-validation API. [Laravel numeric fallback and sizing](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Validation/Concerns/ValidatesAttributes.php#L1683)

`lowercase` and `uppercase` require strings unchanged by the corresponding Unicode case mapping. They reject mixed case and account for full-case expansions: `ß` passes lowercase but fails uppercase because its uppercase mapping expands to `SS`; ligatures are handled similarly. Accented letters and supplementary-plane case pairs are supported. Digits, symbols and scripts without a case mapping can satisfy both rules. These rules do not require letters; combine them with other string/content rules as needed. [Laravel case-validation tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationValidatorTest.php#L2572)

Casing and alphabetic checks use exhaustive predicate observations from pinned PHP 8.4.29 mbstring and PCRE 10.44, rather than host Unicode tables. The two PHP libraries intentionally expose their respective character versions. All 1,112,064 Unicode scalar values are recorded in 2,563 compact property ranges, with an end-to-end fingerprint check. Regenerate them using `tools/fixtures.ps1 -Suite unicode-text-properties -Check -Php <pinned-php>`. The runtime versions and source hashes are recorded in the upstream manifest; the package retains its Unicode notice. Missing, blank and nullable inputs retain normal guards, and non-string present values fail casing rules.

`multiple_of:0.3` requires an exact decimal multiple, so `10.5` passes while `10.6` fails. Signed values and numeric strings are accepted; a zero or nonnumeric divisor fails. Decimal strings retain their precision, including values beyond the integer range. As with other nonimplicit rules, combine it with `required` to require a value.

Its message replacer substitutes only lowercase `:value`; `:Value` and `:VALUE` remain literal, matching the pinned Laravel runtime.

`contains:reader,writer` requires an array or object whose direct values contain every listed value, using Laravel loose comparisons. `doesnt_contain:admin,owner` rejects any listed scalar after string conversion; nested arrays and objects are skipped. The latter treats `1` and `"01"` as different. Quote choices containing commas. Neither rule requires a separate `array` rule.

`date` requires a valid calendar date; a relative expression such as `today` or a time such as `17:44` alone fails this rule. `date_equals`, `before`, `before_or_equal`, `after`, and `after_or_equal` compare parsed dates. Their parameter is parsed as a date first, then resolved as an input-field reference if parsing fails. Ordering references bind to the current row and preserve escaped literal dots. Laravel leaves `date_equals` references raw, without wildcard binding or unescaping. Date message templates replace `:date` with a literal value alias or reference display label.

```csharp
var validator = new JsonValidator(new Dictionary<string, string>
{
    ["start"] = "required|date_format:Y-m-d|after_or_equal:today",
    ["end"] = "required|date_format:Y-m-d|after:start"
}, options =>
{
    options.Clock = TimeProvider.System;
    options.TimeZone = TimeZoneInfo.Utc;
});
```

Clock and timezone default to the system clock and UTC. Configuration is snapshotted at construction, and relative parsing reads the clock once per validation run. Supply a `TimeProvider` for deterministic tests. Supported relative forms include `now`, `today`, `midnight`, `noon`, `yesterday`, `tomorrow`, signed counts of years/months/weeks/days/hours/minutes/seconds (optionally `ago`), and `next`/`last` weekdays. Absolute parsing supports ISO dates/times and offsets, American slash dates, day-first dash/dot dates, English dates and compact numeric clocks. JSON numbers in comparisons are Unix seconds, while numeric strings retain date/time parsing; `@seconds` explicitly denotes a timestamp. Calendar and relative month/year overflows normalize during comparisons, while `date` and strict `date_format` reject invalid calendar dates.

Without a `date_format` declaration, comparisons use whole-second Unix timestamps, including PHP's null ordering and equality behavior. With a format, comparisons use full precision, try the first declared format before general parsing, and use a referenced field's first format when available. A missing/null reference in this formatted branch is ignored, matching Laravel. Declare `required` on the reference when absence should fail. Multiple `date_format` alternatives validate against all formats, but comparisons initially parse only the first one. [Laravel date comparison implementation](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/src/Illuminate/Validation/Concerns/ValidatesAttributes.php#L276)

The reference fixture now includes 734 JSON cases: all 141 representable assertions from seven pinned methods and 593 additional cases evaluated by the locked Laravel runtime. Native PHP DateTime cases are replayed by the native date and date-comparison suites. Parsing currently uses .NET's year range 1–9999 and invariant Gregorian calendar; the complete Carbon/timelib natural-language grammar is not yet ported. Named-zone comparisons use the host's `TimeZoneInfo` offset rules; identifier/abbreviation metadata is pinned, and explicit numeric offsets do not depend on the host timezone database.

`DateValidationRule` composes these declarations. For example, `new DateValidationRule().Format("d/m/Y").BetweenOrEqual(new DateOnly(2024, 1, 1), new DateOnly(2024, 2, 1)).ToString()` emits `date_format:d/m/Y|after_or_equal:01/01/2024|before_or_equal:01/02/2024`. Without `Format`, the declaration starts with `date`, and native bounds use `Y-m-d`. Comparison methods accept strings (including field references), `DateOnly`, `DateTime`, and `DateTimeOffset`; range methods can mix these types. `EqualTo` is the .NET fluent equivalent of Laravel's `equals`, preserving normal object equality semantics.

The builder offers `Before`, `After`, their `OrEqual` variants, `Between`, `BetweenOrEqual`, `BeforeToday`, `AfterToday`, `TodayOrBefore`, `TodayOrAfter`, `Past`, `Future`, `NowOrPast`, `NowOrFuture`, `When` and `Unless`. Relative helpers emit `today`/`now` and resolve against the validator's clock at validation time. Native bounds capture the format in effect when added; later format changes affect the leading declaration and subsequent bounds. Repeated constraints remain in order, matching Laravel's date builder. [Laravel date builder tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationDateRuleTest.php)

Native bound formatting is invariant. `DateOnly` uses midnight UTC; UTC or unspecified `DateTime` values use UTC, and local `DateTime` values retain the system's local offset. `DateTimeOffset` and local date values are represented as fixed offsets rather than named IANA zones: `e` renders `+02:00` and `T` renders `GMT+0200`. These canonical fixed-offset forms are accepted by `date_format` and temporal comparisons. Strings retain Laravel's direct declaration serialization, including comma/pipe separator limitations. The supported validation-format tokens and year limits above still apply.

Extended date formats include `U` for Unix seconds, `p` for `Z` at zero offset (otherwise `+HH:MM`), `z` for a zero-based day of the year, `S` for an ordinal suffix, and `X`/`x` for signed-year syntax within the supported .NET year range. `U` initializes fields and timezone to UTC; subsequent fields can replace them. `z` uses the year already parsed, so put `Y` before `z` when leap-year interpretation matters. Fields are processed in declaration order, including repeated fields and meridians.

Round trips use Laravel's loose equality: numeric-only results may accept an extra positive sign or different leading zeros (`date_format:U` accepts `+1` and `01`). Nonnumeric date strings still need their rendered spelling to match. Numeric fields greedily consume up to their supported width and never backtrack into the next field; a one-second matching timeout applies. The deterministic reference suite includes a 315-case token matrix across 45 formats and seven instants, 80 adjacent-numeric cases, and 46 targeted extended-format regressions.

## Email syntax

Use `email` or `email:rfc` for the pinned Laravel/Egulias RFC syntax checks. `email:strict` additionally rejects warnings such as a single-label domain, quoted local part, comments, or a local part exceeding 64 UTF-8 bytes. `email:filter` follows PHP native-filter syntax; `email:filter_unicode` also permits Unicode letters and numbers in the local part. Native-filter modes require a dotted ASCII domain. All modes reject CR/LF and inputs longer than 254 UTF-8 bytes. Multiple modes are combined with AND, mode names are case sensitive, and unrecognized names fall back to RFC checking. These checks validate syntax, not mailbox ownership or deliverability. Use `email:spoof` for the pinned ICU script-mixing policy, described below. DNS mode requires an application resolver.

`new EmailValidationRule().RfcCompliant().Strict().WithNativeValidation(allowUnicode: true)` composes modes in Laravel's canonical order. Use `ToString()` in declarations or register `ToJsonRule()` in `CustomRules`; both snapshot the current policy. `When` and `Unless` configure a builder conditionally. Register application strategies in `options.EmailValidators["company"] = value => ...` and use `email:company`. The registry is snapshotted at validator construction; strategies receive the original string after the common length/newline guards and can be combined with explicit RFC checking. Missing/blank fields retain ordinary optional-rule behavior; use `required` separately.

The fixture exporter replays six pinned Laravel email test methods through the locked PHP reference runtime, plus syntax and edge matrices (669 cases). Run `tools/fixtures.ps1 -Suite email-validation -Check` with the reference runtime installed. The parser adapts Egulias 4.0.7 behavior with managed .NET Unicode and IP primitives; its MIT notice ships in the package. [Pinned Laravel email tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationValidatorTest.php)

## Email DNS checks

Set `options.EmailDnsResolver` to a synchronous `(host, query) => EmailDnsResponse` adapter, then declare `email:rfc,dns` to combine syntax and DNS checks. Queries distinguish `EmailDnsQuery.AddressAndMailExchange` (A and MX together) from `IPv6Address` (AAAA separately). Return `EmailDnsRecord("MX", "mail.example.net")`, `EmailDnsRecord("A")`, or `EmailDnsRecord("AAAA")` in `Records`; set `HasError` for resolution failures. Choose the application's DNS client, timeout and cache policy in this adapter. No default network resolver is installed; `email:dns` without one fails during validator construction. Unexpected adapter exceptions propagate.

The policy follows pinned Egulias behavior: reject local/reserved suffixes before querying, try the last two labels before progressively deeper subdomains, and stop at the first accepted host. An A/AAAA response can supply a fallback. A lone null-MX target (`null`, empty, `"0"`, or `"."`) fails; a real MX removes null-MX records from consideration. Primary-query failures skip AAAA for that host; AAAA failures leave primary records available. DNS alone does not enforce RFC email syntax. Common 254-byte and newline guards still run first. Host conversion uses .NET `IdnMapping` and lowercase ASCII; advanced IDNA mappings can differ from PHP's ICU UTS46 implementation.

For fluent policies use `new EmailValidationRule().RfcCompliant().ValidateMxRecord(resolver).ToJsonRule()`. Converted rules and validator options snapshot the resolver delegate, while its captured application state remains live. The 196-case DNS reference fixture uses pinned Egulias providers plus injected responses and records exact query order; tests perform no network requests. Regenerate with `tools/fixtures.ps1 -Suite email-dns-validation` using the locked reference runtime and PHP `intl` extension.

Native validators also accept `EmailValidationRule` directly. Additional rules remain complete tokens, and a nested native validator retains typed callback values, file sizing and inherited application services. Registered callbacks use the same native path. See [fluent email rule objects](file-validation.md#fluent-email-rule-objects) for message precedence, literal labels and explicit trusted upload-text adapters.

## Active URLs

Both `JsonValidator` and typed `FileValidator` support string-valued `active_url` fields. Native validation retains upload instances alongside these fields and rejects nonstring values, including objects with `ToString()` overrides. Declare `active_url` and configure `options.ActiveUrlResolver = host => ...` with an application A/AAAA DNS lookup. The callback receives the PHP-style parsed host with a dot appended, preserving its spelling and IPv6 brackets. Return true for a nonempty successful DNS response, false for missing records; callback exceptions fail validation. The rule extracts a host rather than applying the separate `url` syntax rule. It accepts scheme-relative URLs and PHP's bare `host:port` form, preserves malformed host text for the resolver, and rejects invalid port numbers. A successful DNS check does not prove HTTP reachability or URL safety.

Resolver delegates snapshot at validator construction. A declaration without an adapter throws `InvalidOperationException` only when a parsed host needs resolution; missing/blank/nullable fields retain the normal behavior. Use `new ActiveUrlValidationRule(resolver).ToJsonRule()` for explicit custom-rule registration. Failures use the `active_url` message key and `The :attribute field must be a valid URL.` default. The checked-in fixture replays Laravel's provider and fake-DNS assertions plus a host extraction matrix, comparing the exact lookup inputs without live DNS. Regenerate with `tools/fixtures.ps1 -Suite active-url-validation` and the locked reference runtime.

## Password compromise checks

Call `PasswordValidationRule.Min(8).Uncompromised((password, threshold) => verifier.Check(password, threshold), threshold: 0)` to add the pinned Laravel uncompromised policy. The application callback returns true when the password is acceptable; it receives the original password and configured threshold only after all local constraints and configured child-validator after callbacks succeed. Ordinary missing/blank/nullable skips still apply. The callback and threshold snapshot with `ToJsonRule()`.

No breach service is configured or queried automatically. Supply the application's verifier and its timeout, privacy and outage policy; unexpected verifier exceptions propagate. A count-based adapter should accept a password when its breach count is less than or equal to the threshold. Failures use `password.uncompromised` and Laravel's default message, `The given :attribute has appeared in a data leak. Please choose a different :attribute.` Customize this through the child options passed to `ToJsonRule`. Tests use the exact deterministic values and breach counts from pinned `ValidationPasswordRuleTest::testUncompromised`, plus threshold boundaries, snapshots and failure-order cases.

## Browser password-generation hints

Native `FileValidator` declarations accept `PasswordValidationRule` directly, including alongside uploads. Policies retain original values for additional callbacks, inherit parent services and messages, and snapshot builder configuration when registered. Native character checks use Laravel's PCRE expressions. The implicit password rule preserves required, sometimes and nullable guards; character errors retain their mixed-case, letters, symbols, numbers order even after a local bail failure. Compromise callbacks run only after local validation and child after callbacks succeed. No network transport is installed automatically.

`AppliedRules()` returns a detached read-only map of the policy flags, bounds and additional constraints. Enumerating a policy yields its required/sometimes guards, string and size constraints, then additional constraints in order. It does not enumerate character checks or the compromise verifier; keep the policy object for complete enforcement. The `native-password` fixture records 232 observations from all 24 pinned upstream methods plus native values, guards, callbacks, class messages and wildcard/literal labels (1,783 validation cases total), with 11 inspection observations and offline verifier call traces. Regenerate using `tools/fixtures.ps1 -Suite native-password -Check` with the pinned PHP runtime.

`policy.ToPasswordRulesString()` renders Laravel's `passwordrules` attribute value for browser password generation, for example `minlength: 12; maxlength: 64; required: lower; required: upper; required: digit; required: special;`. Hints follow the current builder state in canonical order; mixed case subsumes the separate letters hint. A zero maximum is omitted, matching validation. The method formats numbers invariantly and never invokes a compromise verifier. Set this string through the application's ordinary HTML attribute encoding; server-side validation remains necessary because browser support and Unicode semantics vary. [Pinned hint tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationPasswordRuleTest.php#L546)

## Password policy defaults and presence

Configure application defaults at startup with `PasswordValidationRule.Defaults(() => PasswordValidationRule.Min(12).Letters().Numbers())`. `Default()` and the no-argument `Defaults()` retrieve that policy; an unconfigured or null-returning factory yields a fresh minimum-eight policy. `ResetDefaults()` restores that baseline. Explicit constructors and `Min(...)` do not consult the global defaults.

`Required()` retrieves the default policy and marks it required; `Sometimes()` retrieves it with the ordinary sometimes constraint. Both compose with character, maximum and compromise settings. Converted rules snapshot their presence behavior, and required rules run for missing/blank/nullable values. Sometimes rules skip missing inputs and preserve ordinary nullable behavior. No separate `required` declaration is needed for the required factory.

An instance may also be registered with `Defaults(policy)`. Matching Laravel, retrieval then returns that same mutable builder, and presence factories mutate it. A factory returning a fresh builder on each call keeps independently configured policies separate. The default registration is process-wide; configure it during startup and use `ResetDefaults()` to isolate tests. Default registration/retrieval is atomic, while builder configuration remains ordinary mutable application state. [Pinned defaults and presence tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationPasswordRuleTest.php)

## Fluent email reference coverage

The `fluent-email-validation` fixture replays 330 cases from 25 syntax/spoof/default/message/custom-constraint methods in pinned `ValidationEmailRuleTest`, exercising both declarations and `EmailValidationRule` policies. It verifies the installed builder and validation trait against pinned source hashes and checks original PHP messages as well as outcomes. These cases cover quoting/backslash runs, comments, native-filter variants and Unicode domains/local parts. Regenerate/check it with `tools/fixtures.ps1 -Suite fluent-email-validation -Check` using the locked PHP runtime.

One pinned assertion conflicts with that runtime: `testEmailsThatFailWithNativeValidationAndRfcCompliant` expects RFC mode to reject `" space@domain.com"`, while Egulias 4.0.7 accepts it with a whitespace warning. The exporter requires this exact discrepancy, records `upstreamExpected: false` alongside `valid: true`, and fails for any additional or changed disagreement. LaravelDotnet follows the runtime outcome, also established by the existing email syntax matrix; strict mode rejects the warning. DNS-containing test methods remain outside this fixture; the macro test is replayed as additional constraints.

## Email spoof checks

Use `email:spoof` or `new EmailValidationRule().PreventSpoofing()` to apply the script-mixing restriction policy used by pinned Egulias and PHP ICU 77.1. Combine it with `rfc` or `strict` when email syntax must also be checked. Spoof mode alone permits strings such as `test👨‍💻@domain.com` and does not establish email syntax, mailbox ownership or DNS status. Mode composition, common length/newline guards, messages and optional-field handling follow the other email modes.

The managed implementation uses Unicode 16.0.0 Scripts and Script_Extensions, including supplementary characters, with ICU's augmented-script intersection algorithm. It accepts a single compatible script or Latin combined with permitted Japanese, Korean or Han/Bopomofo scripts. Thus a Cyrillic letter mixed into a Latin domain fails, while permitted East Asian combinations pass. Common/inherited characters and script extensions are handled by the pinned tables rather than .NET regex blocks or host Unicode versions. This implements the ICU `SINGLE_SCRIPT`/restriction-level check selected by Egulias, not additional confusable-pair or numeric-system checks that Egulias leaves disabled.

The data generator validates pinned source hashes and produces 979 script ranges and 174 extension ranges. Run `tools/fixtures.ps1 -Suite unicode-scripts -Check` to reproduce them. The `email-spoof-validation` fixture evaluates 930 cases through the locked PHP runtime, covering every represented script and extension set plus Unicode combinations and mode composition; PHP `intl` is required to regenerate it. Eight original fluent spoof assertions are also replayed by `fluent-email-validation`. The package embeds the data and retains Unicode and ICU notices; no native ICU library or additional NuGet dependency is required by applications.

## Email policy defaults

Set defaults during application startup with `EmailValidationRule.Defaults(() => new EmailValidationRule().RfcCompliant().PreventSpoofing())`. `Default()` and no-argument `Defaults()` retrieve the policy; unconfigured or null-returning factories yield fresh default email policies. `ResetDefaults()` clears the registration. An explicit `new EmailValidationRule()` or ordinary `email` declaration keeps its own policy and does not consult this global registration.

`Defaults(policy)` registers a shared mutable builder instance and returns it by identity, matching Laravel; use a factory returning fresh builders for independent configuration. Compiled JSON rules snapshot their settings even after defaults are changed. Registration/retrieval is atomic and process-wide; configure defaults at startup and isolate tests with `ResetDefaults()`. The fluent reference fixture now also replays the original default-policy and custom-message cases. Messages keep the canonical `email` key, attribute labels and `:input` substitutions for both fluent and declaration APIs.

## Additional fluent email constraints

`new EmailValidationRule().Rules("ends_with:@laravel.com").Rules("min:10")` appends constraints after the email modes. `ToString()` emits ordinary pipe-delimited declarations, and `ToJsonRule(options => ...)` compiles a reusable custom rule with optional application rule registrations and child configuration. Converted rules snapshot declarations and configuration. In .NET, an extension method returning this configured builder provides the behavior of Laravel's email macro example without runtime macros.

Fluent checks use the original input and concrete field path, including wildcard rows and escaped literal keys. Thus `Rules("same:approved_email", "company_policy")` can compare another input field, and a registered `company_policy` callback sees the original input through its context. Added constraints retain their own message keys instead of becoming email errors. Parent messages, labels, value aliases and replacers are inherited; child configuration takes precedence at the same key. Already formatted messages are forwarded once, preserving literal placeholder text inside submitted values.

Nested checks inherit database presence resolution, active-URL resolution, the parent clock snapshot and timezone unless explicitly configured in the child. Child after callbacks see the full input. Use `required` separately on the outer field for presence requirements; nonimplicit fluent email rules still skip missing/blank/nullable inputs. Direct `Passes(string)` evaluates syntax and added ordinary constraints without repeating DNS lookups. For constraints registered by application name, use `ToJsonRule` with the corresponding child registrations.

## Additional password constraints

`PasswordValidationRule.Min(8).Rules("confirmed", "company_password")` adds declarations after string/length checks. Register named application rules through the options passed to `ToJsonRule`, or pass `JsonValidationRule` objects and supported native builders directly: `policy.Rules("bail", Rule.CurrentPassword().Guard("web"))`. Parameterized builders retain their arrays, including when the password policy is nested inside an alternative. A later password `Rules(...)` call replaces the previous additional constraints; `Rules()` clears them. Converted policies snapshot the additional rules.

Checks retain the original input and actual attribute path, so confirmation, cross-field references, wildcard rows and application callbacks use the submitted data. Parent metadata is inherited and child configuration may override it. Failure messages retain their underlying constraint keys and are formatted once. Length/type/custom rules run first, then all selected character requirements, then application after callbacks; `bail` does not suppress the character requirements. Compromise verification runs only after these stages succeed.

Password rules preserve Laravel's implicit-policy behavior with explicit guards for optional missing and nullable blank values. `Required(policy)` and `Sometimes(policy)` can apply presence settings to a specific builder without changing global defaults; the no-argument factories still use defaults. Size message variants follow declared numeric/array/list rules rather than the submitted value's JSON kind.

The `password-validation` fixture replays 130 original assertions from 18 pinned password test methods, including custom closures/objects, messages, presence and breach-check ordering, plus 96 blank/nullable/required/bail matrix cases. The reference uses an injected deterministic compromise verifier with the original breach counts; it makes no HTTP requests. Regenerate/check with `tools/fixtures.ps1 -Suite password-validation -Check` using the locked reference runtime. Callback/object cases map to .NET `JsonValidationRule` callbacks.


Typed multipart `FileValidator` supports the same email declarations, `EmailDnsResolver` and `EmailValidators` options. See [native email validation](file-validation.md) for stringable inputs and upload preservation.


Typed multipart `FileValidator` also supports `in_array` with native strict equality and upload identity. For both APIs, Laravel leaves this rule's reference parameters unescaped: `allowed\.values.*` does not select a literal dotted key. Reference labels are inserted after positional placeholders expand.


Typed `FileValidator` supports `date` and `date_format` using the same text parsers and message behavior. Native `date` additionally accepts `DateOnly`, `DateTime` and `DateTimeOffset` values. Formatted-date rules validate strings or numeric scalars and reject date objects. General `date` validation treats NUL bytes as whitespace and accepts valid Unix timestamp text such as `@0`; `date_format` rejects NUL bytes.


Typed `FileValidator` supports the five date comparisons with native date objects, per-field formats, and snapshotted `Clock`/`TimeZone` options. For both APIs, ordering references bind wildcard rows and unescape literal names; `date_equals` retains its raw reference parameters, matching Laravel. Date messages expand only `:date`, using value aliases for valid nonzero timestamp literals and reference labels otherwise.


Case-insensitive `distinct` uses pinned PHP/PCRE simple case-fold observations rather than host .NET casing tables. The dataset checks all 1,112,064 Unicode scalars and records 1,454 observed case-fold edges, filtering Laravel's grouping folds through PCRE's actual matching behavior. It preserves literal matching and PCRE's final-LF `$` behavior; unsupported newer case pairs remain distinct. Regenerate with `tools/fixtures.ps1 -Suite distinct-case-fold -Check` and the pinned runtime. The package consumer verifies that embedded fold metadata is available.

Enum callbacks also retain typed values when registered in `FileValidator`. Native declaration arrays accept `EnumValidationRule<T>` directly; see [native enum rule objects](file-validation.md#native-enum-rule-objects) for snapshots, pure-enum mode and PHP weak scalar conversions.

Native declaration arrays also accept the six boolean/callback conditional builders directly. Their callbacks prepare per concrete attribute for each data-bound run; see [conditional rule objects](file-validation.md#conditional-rule-objects).

`InRule` and `NotInRule` can also be supplied directly in native declaration arrays. Builders snapshot choice containers and defer leaf string conversion until rule preparation; see [membership rule objects](file-validation.md#membership-rule-objects).

`ArrayValidationRule` composes allowed keys and item-count bounds, for example `new ArrayValidationRule("name", "photo").Min(1).Max(2)`. It supports direct native declarations, fluent file policies and string rendering for JSON validation; see [array rule objects](file-validation.md#array-rule-objects).

`ArrayKeysValidationRule` composes a complete `array_keys` token from keys, collections or enums. Native arrays accept it directly, including deferred stringable parameters and unexpected-key messages; see [array-key rule objects](file-validation.md#array-key-rule-objects).
