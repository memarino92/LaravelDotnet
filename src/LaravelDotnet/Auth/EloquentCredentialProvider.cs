using System.Data.Common;
using System.Security.Claims;
using LaravelDotnet.Database.Eloquent;
using Microsoft.AspNetCore.Identity;

namespace LaravelDotnet.Auth;

public sealed class EloquentCredentialProvider<T>(DbConnection connection, IPasswordHasher<T> passwordHasher,
    Func<T, ClaimsPrincipal> principalFactory, string passwordColumn = "password") : ICredentialProvider
    where T : Model, new()
{
    public Task<ClaimsPrincipal?> AuthenticateAsync(IReadOnlyDictionary<string, object?> credentials,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        cancellationToken.ThrowIfCancellationRequested();
        if (credentials.GetValueOrDefault("password") is not string password)
            return Task.FromResult<ClaimsPrincipal?>(null);
        var lookup = credentials.Where(pair => !pair.Key.Contains("password", StringComparison.Ordinal)).ToArray();
        if (lookup.Length == 0) return Task.FromResult<ClaimsPrincipal?>(null);
        var query = Model.Query<T>(connection);
        foreach (var (key, value) in lookup) query.Where(key, value);
        var model = query.First();
        cancellationToken.ThrowIfCancellationRequested();
        if (model?.GetAttributes().GetValueOrDefault(passwordColumn) is not string hash)
            return Task.FromResult<ClaimsPrincipal?>(null);
        PasswordVerificationResult result;
        try { result = passwordHasher.VerifyHashedPassword(model, hash, password); }
        catch (FormatException) { return Task.FromResult<ClaimsPrincipal?>(null); }
        return Task.FromResult(result == PasswordVerificationResult.Failed ? null : principalFactory(model));
    }
}
