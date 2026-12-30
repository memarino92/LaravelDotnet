using System.Security.Claims;

namespace LaravelDotnet.Auth;

public sealed class CredentialValidationResult
{
    private readonly Func<bool, CancellationToken, Task>? rehash;
    public ClaimsPrincipal Principal { get; internal set; }

    public CredentialValidationResult(ClaimsPrincipal principal, Func<bool, CancellationToken, Task>? rehash = null)
    {
        ArgumentNullException.ThrowIfNull(principal);
        Principal = principal;
        this.rehash = rehash;
    }

    public Task RehashPasswordIfRequiredAsync(bool force = false, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return rehash?.Invoke(force, cancellationToken) ?? Task.CompletedTask;
    }
}
