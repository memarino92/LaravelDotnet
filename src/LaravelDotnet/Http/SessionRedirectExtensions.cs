using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;

namespace LaravelDotnet.Http;

public static class SessionRedirectExtensions
{
    public static string? GetIntendedUrl(this HttpContext context) => context.LaravelSession().Get<string>("url.intended");

    public static HttpContext SetIntendedUrl(this HttpContext context, string url)
    {
        ArgumentException.ThrowIfNullOrEmpty(url);
        context.LaravelSession().Put("url.intended", url);
        return context;
    }

    public static IResult RedirectGuest(this HttpContext context, string destination, int status = 302,
        IReadOnlyDictionary<string, string>? headers = null)
    {
        var response = CreateRedirect(destination, status, headers);
        var request = context.Request;
        var routed = context.GetEndpoint() is not null || context.Features.Get<IExceptionHandlerFeature>()?.Endpoint is not null;
        var intended = HttpMethods.IsGet(request.Method) && routed && !request.ExpectsJson()
            ? request.GetEncodedUrl()
            : request.Headers.Referer.FirstOrDefault() ?? context.LaravelSession().Get<string>("_previous.url")
                ?? UriHelper.BuildAbsolute(request.Scheme, request.Host, request.PathBase, "/");
        context.SetIntendedUrl(intended);
        return response;
    }

    public static IResult RedirectIntended(this HttpContext context, string fallback = "/", int status = 302,
        IReadOnlyDictionary<string, string>? headers = null)
    {
        var response = CreateRedirect(fallback, status, headers);
        var intended = context.LaravelSession().Pull<string>("url.intended");
        return intended is null ? response : CreateRedirect(intended, status, headers);
    }

    private static IResult CreateRedirect(string destination, int status, IReadOnlyDictionary<string, string>? headers)
    {
        ArgumentException.ThrowIfNullOrEmpty(destination);
        if (status is not (301 or 302 or 303 or 307 or 308))
            throw new ArgumentOutOfRangeException(nameof(status), "Use a redirect status of 301, 302, 303, 307, or 308.");
        return new SessionRedirectResult(destination, status, headers?.ToArray() ?? []);
    }

    private sealed class SessionRedirectResult(string destination, int status, KeyValuePair<string, string>[] headers) : IResult
    {
        public Task ExecuteAsync(HttpContext context)
        {
            foreach (var (key, value) in headers) context.Response.Headers[key] = value;
            context.Response.Headers.Location = destination;
            var encoded = HtmlEncoder.Default.Encode(destination);
            return Results.Content($"Redirecting to <a href=\"{encoded}\">{encoded}</a>.", "text/html", statusCode: status).ExecuteAsync(context);
        }
    }
}
