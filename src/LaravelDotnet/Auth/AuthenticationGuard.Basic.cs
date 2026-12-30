using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Auth;

public sealed partial class AuthenticationGuard
{
    public Task<IResult?> BasicAsync(ICredentialProvider provider, string field = "email",
        IReadOnlyDictionary<string, object?>? extraConditions = null, CancellationToken cancellationToken = default) =>
        BasicCoreAsync(provider, field, extraConditions, cancellationToken, persist: true);

    public Task<IResult?> OnceBasicAsync(ICredentialProvider provider, string field = "email",
        IReadOnlyDictionary<string, object?>? extraConditions = null, CancellationToken cancellationToken = default) =>
        BasicCoreAsync(provider, field, extraConditions, cancellationToken, persist: false);

    private async Task<IResult?> BasicCoreAsync(ICredentialProvider provider, string field,
        IReadOnlyDictionary<string, object?>? extraConditions, CancellationToken cancellationToken, bool persist)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentException.ThrowIfNullOrEmpty(field);
        cancellationToken.ThrowIfCancellationRequested();
        if (persist && await CheckAsync()) return null;
        cancellationToken.ThrowIfCancellationRequested();
        var credentials = ReadBasicCredentials(field);
        if (credentials is null || (persist && string.IsNullOrEmpty(credentials[field] as string)))
            return new BasicChallengeResult();
        if (extraConditions is not null)
            foreach (var (key, value) in extraConditions) credentials[key] = value;
        var authenticated = persist
            ? await AttemptAsync(provider, credentials, cancellationToken: cancellationToken)
            : await OnceAsync(provider, credentials, cancellationToken);
        return authenticated ? null : new BasicChallengeResult();
    }

    private Dictionary<string, object?>? ReadBasicCredentials(string field)
    {
        var headers = context.Request.Headers.Authorization;
        if (headers.Count != 1 || !AuthenticationHeaderValue.TryParse(headers[0], out var header)
            || !header.Scheme.Equals("Basic", StringComparison.OrdinalIgnoreCase) || header.Parameter is null)
            return null;
        string decoded;
        try { decoded = new UTF8Encoding(false, true).GetString(Convert.FromBase64String(header.Parameter)); }
        catch (FormatException) { return null; }
        catch (DecoderFallbackException) { return null; }
        var separator = decoded.IndexOf(':');
        if (separator < 0 || decoded.Any(char.IsControl)) return null;
        return new Dictionary<string, object?> { [field] = decoded[..separator], ["password"] = decoded[(separator + 1)..] };
    }

    private sealed class BasicChallengeResult : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.StatusCode = StatusCodes.Status401Unauthorized;
            httpContext.Response.Headers.WWWAuthenticate = "Basic";
            return Task.CompletedTask;
        }
    }
}
