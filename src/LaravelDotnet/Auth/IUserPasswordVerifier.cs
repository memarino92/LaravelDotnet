using System.Security.Claims;

namespace LaravelDotnet.Auth;

/// <summary>Checks an existing principal's password without logging in or updating its hash.</summary>
public interface IUserPasswordVerifier
{
    Task<bool> VerifyPasswordAsync(ClaimsPrincipal principal, string password, CancellationToken cancellationToken = default);
}
