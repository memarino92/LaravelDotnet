namespace LaravelDotnet.Validation;

internal delegate JsonValidator NativeValidationCompiler(object[] declarations, JsonValidator configuration);

internal static class NativeValidationDeclarations
{
    private sealed class FrozenDatabaseRule(DatabaseRuleSnapshot snapshot) : DatabaseValidationRule
    {
        internal override DatabaseRuleSnapshot Snapshot() => snapshot;
    }

    internal static object[] Capture(IEnumerable<object> declarations) => declarations.SelectMany(rule => rule switch
    {
        INativeValidationRule policy => new object[] { policy.SnapshotNativeRule() },
        INativeRuleBundle bundle => bundle.ToString().Split('|').Cast<object>().ToArray(),
        DatabaseValidationRule database => [new FrozenDatabaseRule(database.Snapshot())],
        IParameterizedValidationRule parameterized => [new ParameterizedRuleSnapshot(parameterized.ToArray())],
        string or JsonValidationRule or INativeStringRule => [rule],
        _ => throw new ArgumentException("Constraints require declarations or supported validation rule objects.", nameof(declarations))
    }).ToArray();
}

internal sealed record NativeValidationServices(IFileMimeTypeGuesser MimeTypeGuesser, IImageDimensionsReader DimensionsReader,
    IReadOnlyDictionary<string, JsonValidationRule> CustomRules, Func<string, bool>? ActiveUrlResolver,
    IReadOnlyDictionary<string, Func<string, bool>> EmailValidators, Func<string, EmailDnsQuery, EmailDnsResponse>? EmailDnsResolver,
    IReadOnlyDictionary<string, DatabaseRuleSnapshot> DatabaseRules, Func<Microsoft.AspNetCore.Http.IFormFile, string>? EmailFileStringValue)
{
    internal static NativeValidationServices Default { get; } = new(LibmagicFileMimeTypeGuesser.Instance, ImageHeaderDimensionsReader.Instance,
        new Dictionary<string, JsonValidationRule>(), null, new Dictionary<string, Func<string, bool>>(), null, new Dictionary<string, DatabaseRuleSnapshot>(), null);
}
