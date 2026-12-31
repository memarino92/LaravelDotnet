namespace LaravelDotnet.Validation;

/// <summary>Checks the current user's password, optionally selecting an authentication guard.</summary>
public sealed class CurrentPasswordValidationRule : ParameterizedValidationRule
{
    private string? guard;
    public CurrentPasswordValidationRule Guard(string guard)
    { ArgumentNullException.ThrowIfNull(guard); this.guard = guard; return this; }
    public override IReadOnlyList<object?> ToArray() => guard is null ? ["current_password"] : ["current_password", guard];

    internal static JsonValidationRule NativeRule() => new(_ => throw new InvalidOperationException("Current-password validation requires ValidateAsync or ValidatedAsync."))
    {
        MessageName = "current_password",
        AsyncValidate = async (context, token) =>
        {
            var verifier = context.ResolveCurrentPassword!() ?? throw new InvalidOperationException("Current-password validation requires an ICurrentPasswordVerifier.");
            var value = context.NativeInput is null ? LaravelDotnet.Support.JsonData.ConvertJson(context.Value) : context.NativeValue;
            if (!await verifier.VerifyAsync(value, context.Parameters.FirstOrDefault(), token).ConfigureAwait(false))
                context.Fail("The password is incorrect.");
        }
    };
}
