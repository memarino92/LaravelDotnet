using System.Security.Claims;

namespace LaravelDotnet.Auth;

public sealed partial class AuthenticationGuard
{
    public Task<ClaimsPrincipal?> LoginUsingIdAsync(IUserIdentifierProvider provider, object identifier,
        bool remember = false, CancellationToken cancellationToken = default) =>
        LoginIdentifierAsync(provider, identifier, persist: true, remember, cancellationToken);

    public Task<ClaimsPrincipal?> OnceUsingIdAsync(IUserIdentifierProvider provider, object identifier,
        CancellationToken cancellationToken = default) =>
        LoginIdentifierAsync(provider, identifier, persist: false, remember: false, cancellationToken);

    private async Task<ClaimsPrincipal?> LoginIdentifierAsync(IUserIdentifierProvider provider, object identifier,
        bool persist, bool remember, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(identifier);
        cancellationToken.ThrowIfCancellationRequested();
        var principal = await provider.RetrieveByIdAsync(identifier, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (principal is null) return null;
        if (persist) await LoginAsync(principal, remember);
        else SetUser(principal);
        return principal;
    }
}
