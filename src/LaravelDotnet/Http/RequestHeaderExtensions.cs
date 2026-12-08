using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Http;

public static class RequestHeaderExtensions
{
    public static string? BearerToken(this HttpRequest request)
    {
        const string scheme = "Bearer ";
        var header = request.Headers.Authorization.FirstOrDefault();
        if (header is null) return null;
        var position = header.LastIndexOf(scheme, StringComparison.OrdinalIgnoreCase);
        if (position < 0) return null;
        var start = position + scheme.Length;
        var comma = header.IndexOf(',', start);
        return comma < 0 ? header[start..] : header[start..comma];
    }

    public static bool IsAjax(this HttpRequest request) =>
        request.Headers["X-Requested-With"].FirstOrDefault() == "XMLHttpRequest";

    public static bool IsPjax(this HttpRequest request) =>
        request.Headers["X-PJAX"].FirstOrDefault() is not (null or "" or "0");

    public static bool IsPrefetch(this HttpRequest request)
    {
        var purpose = request.Headers["Sec-Purpose"].FirstOrDefault().AsSpan();
        var separator = purpose.IndexOf(';');
        if (separator >= 0) purpose = purpose[..separator];
        return string.Equals(request.Headers["X-Moz"].FirstOrDefault(), "prefetch", StringComparison.OrdinalIgnoreCase)
            || string.Equals(request.Headers["Purpose"].FirstOrDefault(), "prefetch", StringComparison.OrdinalIgnoreCase)
            || purpose.Trim(" \t\n\r\0\v").Equals("prefetch", StringComparison.OrdinalIgnoreCase);
    }
}
