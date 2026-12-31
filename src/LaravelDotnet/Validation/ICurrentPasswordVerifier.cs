namespace LaravelDotnet.Validation;

/// <summary>Checks a supplied value against the selected guard's current authenticated user.</summary>
public interface ICurrentPasswordVerifier
{
    ValueTask<bool> VerifyAsync(object? value, string? guard, CancellationToken cancellationToken = default);
}
