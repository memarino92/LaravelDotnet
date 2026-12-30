using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LaravelDotnet.Auth;

public static class RequestGuardExtensions
{
    public static AuthenticationBuilder AddRequestGuard(this AuthenticationBuilder builder, string scheme,
        Func<HttpContext, CancellationToken, Task<ClaimsPrincipal?>> resolve)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrEmpty(scheme);
        ArgumentNullException.ThrowIfNull(resolve);
        return builder.AddScheme<RequestGuardOptions, RequestGuardHandler>(scheme, options => options.Resolve = resolve);
    }

    public static AuthenticationBuilder AddRequestGuard(this AuthenticationBuilder builder, string scheme,
        Func<HttpContext, ClaimsPrincipal?> resolve)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        return builder.AddRequestGuard(scheme, (context, _) => Task.FromResult(resolve(context)));
    }
}

public sealed class RequestGuardOptions : AuthenticationSchemeOptions
{
    public Func<HttpContext, CancellationToken, Task<ClaimsPrincipal?>> Resolve { get; set; } =
        (_, _) => Task.FromResult<ClaimsPrincipal?>(null);
}

public sealed class RequestGuardHandler(IOptionsMonitor<RequestGuardOptions> options, ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<RequestGuardOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        Context.RequestAborted.ThrowIfCancellationRequested();
        var principal = await Options.Resolve(Context, Context.RequestAborted);
        Context.RequestAborted.ThrowIfCancellationRequested();
        return principal is null ? AuthenticateResult.NoResult()
            : AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }
}
