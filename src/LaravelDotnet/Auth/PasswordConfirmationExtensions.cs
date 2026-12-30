using LaravelDotnet.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LaravelDotnet.Auth;

public sealed class PasswordConfirmationOptions
{
    public TimeSpan Timeout { get; set; } = TimeSpan.FromHours(3);
    public string RouteName { get; set; } = "password.confirm";
}

public static class PasswordConfirmationExtensions
{
    public static void ConfirmPassword(this HttpContext context) =>
        context.LaravelSession().PasswordConfirmed(context.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System);

    public static RouteHandlerBuilder WithPasswordConfirmation(this RouteHandlerBuilder route,
        string? confirmationRoute = null, TimeSpan? timeout = null)
    {
        if (timeout < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timeout));
        return route.AddEndpointFilter(async (invocation, next) =>
        {
            var context = invocation.HttpContext;
            var options = context.RequestServices.GetService<IOptions<PasswordConfirmationOptions>>()?.Value ?? new();
            var duration = timeout ?? options.Timeout;
            if (duration < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timeout));
            var clock = context.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System;
            await context.Session.LoadAsync(context.RequestAborted);
            var session = context.LaravelSession();
            var confirmed = session.Get<long>("auth.password_confirmed_at");
            if (clock.GetUtcNow().ToUnixTimeSeconds() - (double)confirmed <= duration.TotalSeconds)
                return await next(invocation);
            if (context.Request.ExpectsJson())
                return Results.Json(new { message = "Password confirmation required." }, statusCode: 423);
            var name = confirmationRoute ?? options.RouteName;
            var path = context.RequestServices.GetRequiredService<LinkGenerator>().GetPathByName(context, name, values: null)
                ?? throw new InvalidOperationException($"Password confirmation route '{name}' was not found.");
            var intended = HttpMethods.IsGet(context.Request.Method) ? context.Request.GetEncodedUrl()
                : context.Request.Headers.Referer.FirstOrDefault() ?? session.Get<string>("_previous.url")
                    ?? UriHelper.BuildAbsolute(context.Request.Scheme, context.Request.Host, context.Request.PathBase, "/");
            session.Put("url.intended", intended);
            return Results.Redirect(path);
        });
    }
}
