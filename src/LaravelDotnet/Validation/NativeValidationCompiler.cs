namespace LaravelDotnet.Validation;

internal delegate JsonValidator NativeValidationCompiler(object[] declarations, JsonValidator configuration);

internal sealed record NativeValidationServices(IFileMimeTypeGuesser MimeTypeGuesser, IImageDimensionsReader DimensionsReader,
    IReadOnlyDictionary<string, JsonValidationRule> CustomRules, Func<string, bool>? ActiveUrlResolver,
    IReadOnlyDictionary<string, Func<string, bool>> EmailValidators, Func<string, EmailDnsQuery, EmailDnsResponse>? EmailDnsResolver,
    IReadOnlyDictionary<string, DatabaseRuleSnapshot> DatabaseRules, Func<Microsoft.AspNetCore.Http.IFormFile, string>? EmailFileStringValue);
