using System.Data.Common;
using System.Security.Claims;
using LaravelDotnet.Database.Eloquent;
using Microsoft.AspNetCore.Identity;

namespace LaravelDotnet.Auth;

public sealed class EloquentCredentialProvider<T>(DbConnection connection, IPasswordHasher<T> passwordHasher,
    Func<T, ClaimsPrincipal> principalFactory, string passwordColumn = "password", DbTransaction? transaction = null) : ICredentialProvider
    where T : Model, new()
{
    public LaravelDotnet.Events.EventDispatcher? EventDispatcher { get; set; }

    public async Task<ClaimsPrincipal?> AuthenticateAsync(IReadOnlyDictionary<string, object?> credentials,
        CancellationToken cancellationToken = default) => (await ValidateCredentialsAsync(credentials, cancellationToken))?.Principal;

    public Task<CredentialValidationResult?> ValidateCredentialsAsync(IReadOnlyDictionary<string, object?> credentials,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        cancellationToken.ThrowIfCancellationRequested();
        if (credentials.GetValueOrDefault("password") is not string password)
            return Task.FromResult<CredentialValidationResult?>(null);
        var lookup = credentials.Where(pair => !pair.Key.Contains("password", StringComparison.Ordinal)).ToArray();
        if (lookup.Length == 0) return Task.FromResult<CredentialValidationResult?>(null);
        var query = Model.Query<T>(connection, transaction);
        query.EventDispatcher = EventDispatcher;
        foreach (var (key, value) in lookup) query.Where(key, value);
        var model = query.First();
        cancellationToken.ThrowIfCancellationRequested();
        if (model?.GetAttributes().GetValueOrDefault(passwordColumn) is not string hash)
            return Task.FromResult<CredentialValidationResult?>(null);
        PasswordVerificationResult result;
        try { result = passwordHasher.VerifyHashedPassword(model, hash, password); }
        catch (FormatException) { return Task.FromResult<CredentialValidationResult?>(null); }
        cancellationToken.ThrowIfCancellationRequested();
        if (result == PasswordVerificationResult.Failed) return Task.FromResult<CredentialValidationResult?>(null);
        var needsRehash = result == PasswordVerificationResult.SuccessRehashNeeded;
        return Task.FromResult<CredentialValidationResult?>(new(principalFactory(model), Rehash));

        Task Rehash(bool force, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!needsRehash && !force) return Task.CompletedTask;
            var hash = passwordHasher.HashPassword(model, password);
            token.ThrowIfCancellationRequested();
            model.ForceFill(new Dictionary<string, object?> { [passwordColumn] = hash });
            needsRehash = false;
            model.Save(connection, transaction);
            return Task.CompletedTask;
        }
    }
}
