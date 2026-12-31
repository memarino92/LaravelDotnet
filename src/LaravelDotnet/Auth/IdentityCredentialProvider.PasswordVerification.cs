using System.Security.Claims;
using Microsoft.AspNetCore.Identity;

namespace LaravelDotnet.Auth;

public sealed partial class IdentityCredentialProvider<TUser> where TUser : class
{
    public async Task<bool> VerifyPasswordAsync(ClaimsPrincipal principal, string password, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(password);
        cancellationToken.ThrowIfCancellationRequested();
        var user = await users.GetUserAsync(principal).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (user is null) return false;
        var hash = await passwords.GetPasswordHashAsync(user, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (hash is null) return false;
        PasswordVerificationResult result;
        try { result = users.PasswordHasher.VerifyHashedPassword(user, hash, password); }
        catch (FormatException) { return false; }
        cancellationToken.ThrowIfCancellationRequested();
        return result != PasswordVerificationResult.Failed;
    }
}
