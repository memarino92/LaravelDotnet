using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Http;

// Symfony RedirectResponse's default URI response. See LICENSE.symfony.md.
public sealed class UriRedirectResponse : IResult
{
    public UriRedirectResponse(string targetUrl)
    {
        ArgumentException.ThrowIfNullOrEmpty(targetUrl);
        TargetUrl = targetUrl;
    }
    public string TargetUrl { get; }
    public int StatusCode => StatusCodes.Status302Found;
    public string ContentType => "text/html; charset=utf-8";
    public string Content
    {
        get
        {
            var escaped = TargetUrl.Replace("&", "&amp;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal).Replace("'", "&#039;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
            return $"""
                <!DOCTYPE html>
                <html>
                    <head>
                        <meta charset="UTF-8" />
                        <meta http-equiv="refresh" content="0;url='{escaped}'" />

                        <title>Redirecting to {escaped}</title>
                    </head>
                    <body>
                        Redirecting to <a href="{escaped}">{escaped}</a>.
                    </body>
                </html>
                """.ReplaceLineEndings("\n");
        }
    }
    public Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        httpContext.Response.Headers.Location = TargetUrl;
        httpContext.Response.Headers.CacheControl = "no-cache, private";
        return Results.Content(Content, ContentType, statusCode: StatusCode).ExecuteAsync(httpContext);
    }
}
