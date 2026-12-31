namespace LaravelDotnet.Validation;

/// <summary>Supplies a rule name followed by parameters without legacy string serialization.</summary>
public interface IParameterizedValidationRule
{
    IReadOnlyList<object?> ToArray();
}

/// <summary>Base for Laravel rule builders that preserve their parameter lists.</summary>
public abstract class ParameterizedValidationRule : IParameterizedValidationRule, INativeStringRule
{
    public abstract IReadOnlyList<object?> ToArray();

    public override string ToString()
    {
        var values = ToArray();
        var name = NativeRuleDeclaration.ParameterText(values[0]);
        return values.Count == 1 ? name : name + ":" + string.Join(',', values.Skip(1).Select(value =>
        {
            var text = NativeRuleDeclaration.ParameterText(value);
            return text.Contains(',') || text.Contains('"') ? "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : text;
        }));
    }
}

internal sealed class ParameterizedRuleSnapshot(IReadOnlyList<object?> values) : ParameterizedValidationRule
{
    private readonly object?[] values = values.Select(LaravelDotnet.Support.Arr.Copy).ToArray();
    public override IReadOnlyList<object?> ToArray() => values.Select(LaravelDotnet.Support.Arr.Copy).ToArray();
}
