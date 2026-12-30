using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using LaravelDotnet.Http;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Auth;

public sealed class TokenCredentialProvider : ICredentialProvider
{
    private readonly IUserTokenProvider provider;
    public string InputKey { get; }
    public string StorageKey { get; }
    public bool HashTokens { get; }

    public TokenCredentialProvider(IUserTokenProvider provider, string inputKey = "api_token",
        string storageKey = "api_token", bool hashTokens = false)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentException.ThrowIfNullOrEmpty(inputKey);
        ArgumentException.ThrowIfNullOrEmpty(storageKey);
        this.provider = provider;
        InputKey = inputKey;
        StorageKey = storageKey;
        HashTokens = hashTokens;
    }

    public async Task<ClaimsPrincipal?> AuthenticateAsync(IReadOnlyDictionary<string, object?> credentials,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        cancellationToken.ThrowIfCancellationRequested();
        if (credentials.GetValueOrDefault(InputKey) is not string token || token is "" or "0") return null;
        var stored = HashTokens ? Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token))) : token;
        var principal = await provider.RetrieveByTokenAsync(StorageKey, stored, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return principal;
    }

    public async Task<ClaimsPrincipal?> AuthenticateRequestAsync(HttpRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        var input = await request.ReadLaravelInputAsync(cancellationToken);
        var token = input.Query(InputKey);
        if (!Arr.Truthy(token)) token = input.Input(InputKey);
        if (!Arr.Truthy(token)) token = request.BearerToken();
        if (!Arr.Truthy(token)) token = BasicPassword(request);
        return await AuthenticateAsync(new Dictionary<string, object?> { [InputKey] = token }, cancellationToken);
    }

    private static string? BasicPassword(HttpRequest request)
    {
        if (request.Headers.Authorization.Count != 1
            || !AuthenticationHeaderValue.TryParse(request.Headers.Authorization[0], out var header)
            || !header.Scheme.Equals("Basic", StringComparison.OrdinalIgnoreCase) || header.Parameter is null) return null;
        try
        {
            var decoded = new UTF8Encoding(false, true).GetString(Convert.FromBase64String(header.Parameter));
            var separator = decoded.IndexOf(':');
            return separator < 0 || decoded.Any(char.IsControl) ? null : decoded[(separator + 1)..];
        }
        catch (FormatException) { return null; }
        catch (DecoderFallbackException) { return null; }
    }
}

public static class TokenGuardExtensions
{
    public static AuthenticationBuilder AddTokenGuard(this AuthenticationBuilder builder, string scheme,
        Func<IServiceProvider, TokenCredentialProvider> provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        return builder.AddRequestGuard(scheme, (context, cancellationToken) =>
            provider(context.RequestServices).AuthenticateRequestAsync(context.Request, cancellationToken));
    }
}
