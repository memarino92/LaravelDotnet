# Uploaded-file validation

`FileValidator` validates typed request maps containing ASP.NET Core `IFormFile` instances. It shares the framework's field traversal, wildcard expansion, message formatting and error envelope. The first supported file contracts are presence, file type, client extensions and size; MIME/content sniffing, image dimensions and encoding checks remain separate port work.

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
    ["avatar"] = new FileValidationRule().Required().Extensions("png", "jpg").Max("2mb")
});
```

The endpoint filter parses the request and returns the ordinary `message`/`errors` JSON envelope with status 422 before invoking the handler on validation failure. Malformed form data returns 400. File streams remain available to the handler and belong to the active request. ASP.NET Core supplies multipart parsing and body limits; the metadata validators never open or copy file streams.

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

`Validate` returns a `MessageBag`; `ValidateOrThrow` raises `ValidationException` on failure. Rules and options snapshot at construction. Use `StopOnFirstFailure` to stop before the next field after a field fails. Wildcard groups and escaped literal keys such as `profile\.photo` follow the same conventions as JSON validation. A missing wildcard group produces no child matches; validate an explicit required file field when presence is required.

Supported declarations are `file`, `extensions`, `min`, `max`, `size`, `between`, `required`, `nullable`, `sometimes` and `bail`. Unknown declarations fail at construction. Optional missing/blank-string fields skip ordinary checks. `nullable` also skips null values; `required` rejects missing or empty values. A zero-byte `IFormFile` is present and can pass `file`/`required`; use a minimum to require content. Non-file scalar values fail `file` even when a client submits a filename as text.

## Fluent policies and sizes

`new FileValidationRule()` starts with `file`. Configure it with `Required`, `Nullable`, `Sometimes`, `Bail`, `Extensions`, `Min`, `Max`, `Size`, `Between`, `When` and `Unless`. `ToString()` returns normalized Laravel declarations, and `Passes(value)` checks a single supplied value. Later bound/extension calls update the builder; already constructed validators retain their snapshots.

Numeric size bounds are kilobytes measured as `IFormFile.Length / 1024`, with inclusive bounds and fractional sizes preserved. Human-readable `kb`, `mb`, `gb` and `tb` strings follow pinned Laravel's decimal conversion and rounding: `1mb` becomes 1,000 kilobytes, `1gb` becomes 1,000,000, and `1tb` becomes 1,000,000,000. Thus `Max(1024)` and `Max("1mb")` have different limits. Suffixes are case insensitive and surrounding spaces are trimmed. Invalid suffixes fail during builder configuration. Trimming/case conversion follows PHP's ASCII behavior, and rounded negative zero remains `-0` in declarations.

File-size messages use `min.file`, `max.file`, `size.file` and `between.file`, with their ordinary bound placeholders. Generic `min`/`max` templates are also supported. Submitted files retain object semantics for `:input`. Attribute labels and positional placeholders work on concrete/wildcard fields.

## Client extensions

`Extensions("PNG", "jpg")` normalizes allowed extensions to ASCII lowercase. Checks use the final client filename extension; they do not infer content from the filename or trust the client Content-Type as proof of content. Literal declaration parameters preserve their whitespace; rule names are trimmed independently. In literal declarations, use lowercase extension parameters, matching Laravel's comparison semantics. Numeric extension strings retain PHP loose equality, so an extension `00` matches an allowed `0`. An empty extension list on a builder removes the constraint.

The pinned PHP-upload rule blocks `php`, `php3`, `php4`, `php5`, `php7`, `php8`, `phtml` and `phar` extensions unless the parameters explicitly include `php`; the extension must still appear in the allowed list. The port retains that behavior. Content-based MIME and image policies will add separate checks.

## Reference coverage

`file-validation` contains 349 cases: 38 original assertions from ten pinned `ValidationFileRuleTest` methods plus 311 size, extension, human-unit and presence cases evaluated by the locked Laravel runtime. The reference adapter uses real temporary Symfony uploaded-file instances with declared size metadata, matching Laravel's fake-file size contract; temporary files are cleaned up. Three rejected human-size suffix cases are also verified against the runtime. The PNG fixture and framework sources are hash pinned.

Run `tools/fixtures.ps1 -Suite file-validation -Check` with the locked reference runtime to reproduce the data. .NET tests include metadata-only files whose stream methods throw and loopback multipart requests covering errors, malformed forms, nested groups and readable content after validation. [Pinned Laravel file tests](https://github.com/laravel/framework/blob/d511e1f6376ba37d2de4bd30cefc4acbd1b800ea/tests/Validation/ValidationFileRuleTest.php)
