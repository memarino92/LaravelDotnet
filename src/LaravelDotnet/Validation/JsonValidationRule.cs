namespace LaravelDotnet.Validation;

/// <summary>A synchronous application validation rule. Report failures through the supplied context.</summary>
public sealed class JsonValidationRule
{
    private readonly Action<JsonFieldValidationContext> validate;

    public JsonValidationRule(Action<JsonFieldValidationContext> validate, bool implicitRule = false, bool dependent = false)
    {
        ArgumentNullException.ThrowIfNull(validate);
        this.validate = validate;
        IsImplicit = implicitRule;
        IsDependent = dependent;
    }

    /// <summary>Whether to run for missing, blank and nullable values.</summary>
    public bool IsImplicit { get; }

    /// <summary>Whether parameters are field references whose wildcards bind to the current row.</summary>
    public bool IsDependent { get; }

    internal void Apply(JsonFieldValidationContext context) => validate(context);
    internal string? MessageName { get; init; }
    internal string? NativeMessageClass { get; init; }
    internal Func<JsonValidationRule>? PrepareNative { get; init; }
    internal Func<NativeValidationCompiler, JsonValidationRule>? BindNative { get; init; }

    /// <summary>Creates a typed enum rule. A nonempty only list takes precedence over except.</summary>
    public static JsonValidationRule Enum<T>(IEnumerable<T>? only = null, IEnumerable<T>? except = null) where T : struct, Enum =>
        new EnumValidationRule<T>().Only(only ?? []).Except(except ?? []).ToJsonRule();
}
