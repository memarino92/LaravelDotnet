using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Http;

public static class CsrfExtensions
{
    public static IServiceCollection AddLaravelCsrf(this IServiceCollection services)
    {
        services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-CSRF-TOKEN";
            options.FormFieldName = "_token";
        });
        return services;
    }

    public static string CsrfToken(this HttpContext context)
    {
        var antiforgery = context.RequestServices.GetRequiredService<IAntiforgery>();
        var token = antiforgery.GetAndStoreTokens(context).RequestToken!;
        context.Response.Cookies.Append("XSRF-TOKEN", Uri.EscapeDataString(token), new CookieOptions
        {
            HttpOnly = false,
            Secure = context.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = "/"
        });
        return token;
    }

    public static RouteHandlerBuilder WithCsrfProtection(this RouteHandlerBuilder route) =>
        route.AddEndpointFilter(async (invocation, next) =>
        {
            var context = invocation.HttpContext;
            var method = context.Request.Method;
            if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method))
                return await next(invocation);
            var antiforgery = context.RequestServices.GetRequiredService<IAntiforgery>();
            if (!context.Request.Headers.ContainsKey("X-CSRF-TOKEN") &&
                context.Request.Headers.TryGetValue("X-XSRF-TOKEN", out var encoded))
                context.Request.Headers["X-CSRF-TOKEN"] = Uri.UnescapeDataString(encoded.ToString());
            try { await antiforgery.ValidateRequestAsync(context); }
            catch (AntiforgeryValidationException)
            {
                return Results.Json(new { message = "CSRF token mismatch." }, statusCode: 419);
            }
            return await next(invocation);
        });
}
