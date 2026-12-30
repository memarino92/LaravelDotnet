using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Auth;

public sealed class AuthenticationGuard(HttpContext context, string? scheme = null)
{
    private bool resolved;
    private ClaimsPrincipal? user;

    public async Task<bool> AttemptAsync(ICredentialProvider provider, IReadOnlyDictionary<string, object?> credentials,
        bool remember = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(credentials);
        cancellationToken.ThrowIfCancellationRequested();
        var principal = await provider.AuthenticateAsync(credentials, cancellationToken);
        if (principal is null) return false;
        await LoginAsync(principal, remember);
        return true;
    }

    public async Task<bool> ValidateAsync(ICredentialProvider provider, IReadOnlyDictionary<string, object?> credentials,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(credentials);
        cancellationToken.ThrowIfCancellationRequested();
        return await provider.AuthenticateAsync(credentials, cancellationToken) is not null;
    }

    public async Task<ClaimsPrincipal?> UserAsync()
    {
        if (resolved) return user;
        var result = await context.AuthenticateAsync(scheme);
        user = result.Succeeded ? result.Principal : null;
        resolved = true;
        return user;
    }

    public async Task<bool> CheckAsync() => await UserAsync() is not null;
    public async Task<bool> GuestAsync() => !await CheckAsync();
    public async Task<string?> IdAsync(string claimType = ClaimTypes.NameIdentifier) =>
        (await UserAsync())?.FindFirst(claimType)?.Value;

    public async Task LoginAsync(ClaimsPrincipal principal, bool remember = false)
    {
        ArgumentNullException.ThrowIfNull(principal);
        await context.SignInAsync(scheme, principal, new AuthenticationProperties { IsPersistent = remember });
        user = principal;
        resolved = true;
        context.User = principal;
    }

    public async Task LogoutAsync()
    {
        await context.SignOutAsync(scheme);
        user = null;
        resolved = true;
        context.User = new ClaimsPrincipal(new ClaimsIdentity());
    }
}
