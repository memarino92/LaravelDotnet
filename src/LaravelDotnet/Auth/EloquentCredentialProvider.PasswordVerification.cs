using System.Security.Claims;
using LaravelDotnet.Database.Eloquent;
using Microsoft.AspNetCore.Identity;

namespace LaravelDotnet.Auth;

public sealed partial class EloquentCredentialProvider<T> where T : Model, new()
{
    public Task<bool> VerifyPasswordAsync(ClaimsPrincipal principal, string password, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(password);
        cancellationToken.ThrowIfCancellationRequested();
        var identifier = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (identifier is null) return Task.FromResult(false);
        var query = NewQuery();
        cancellationToken.ThrowIfCancellationRequested();
        var model = query.Where(identifierColumn ?? new T().KeyName, identifier).First();
        cancellationToken.ThrowIfCancellationRequested();
        if (model?.GetAttributes().GetValueOrDefault(passwordColumn) is not string hash) return Task.FromResult(false);
        PasswordVerificationResult result;
        try { result = passwordHasher.VerifyHashedPassword(model, hash, password); }
        catch (FormatException) { return Task.FromResult(false); }
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(result != PasswordVerificationResult.Failed);
    }
}
