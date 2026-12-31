namespace LaravelDotnet.Validation;

/// <summary>Validates timezone identifiers in a region or country group.</summary>
public sealed class TimezoneValidationRule(params object?[] arguments) : ParameterizedValidationRule
{
    private readonly object?[] arguments = NativeRuleDeclaration.Capture(arguments);
    public override IReadOnlyList<object?> ToArray() => ["timezone", .. arguments.Select(LaravelDotnet.Support.Arr.Copy)];
}
