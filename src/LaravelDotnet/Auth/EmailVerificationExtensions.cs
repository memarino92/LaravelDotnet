using LaravelDotnet.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Auth;

public static class EmailVerificationExtensions
{
    public static RouteHandlerBuilder WithVerifiedEmail<TUser>(this RouteHandlerBuilder route,
        string confirmationRoute = "verification.notice") where TUser : class =>
        route.WithVerifiedEmail(async (context, cancellationToken) =>
        {
            var manager = context.RequestServices.GetRequiredService<UserManager<TUser>>();
            var user = await manager.GetUserAsync(context.User);
            cancellationToken.ThrowIfCancellationRequested();
            return user is not null && await manager.IsEmailConfirmedAsync(user);
        }, confirmationRoute);

    public static RouteHandlerBuilder WithVerifiedEmail(this RouteHandlerBuilder route,
        Func<HttpContext, bool> verified, string confirmationRoute = "verification.notice")
    {
        ArgumentNullException.ThrowIfNull(verified);
        return route.WithVerifiedEmail((context, _) => Task.FromResult(verified(context)), confirmationRoute);
    }

    public static RouteHandlerBuilder WithVerifiedEmail(this RouteHandlerBuilder route,
        Func<HttpContext, CancellationToken, Task<bool>> verified, string confirmationRoute = "verification.notice")
    {
        ArgumentNullException.ThrowIfNull(verified);
        ArgumentException.ThrowIfNullOrEmpty(confirmationRoute);
        return route.AddEndpointFilter(async (invocation, next) =>
        {
            var context = invocation.HttpContext;
            context.RequestAborted.ThrowIfCancellationRequested();
            var confirmed = context.User.Identity?.IsAuthenticated == true && await verified(context, context.RequestAborted);
            context.RequestAborted.ThrowIfCancellationRequested();
            if (confirmed) return await next(invocation);
            if (context.Request.ExpectsJson())
                return Results.Json(new { message = "Your email address is not verified." }, statusCode: 403);
            var path = context.RequestServices.GetRequiredService<LinkGenerator>().GetPathByName(context, confirmationRoute, values: null)
                ?? throw new InvalidOperationException($"Email verification route '{confirmationRoute}' was not found.");
            return context.RedirectGuest(path);
        });
    }
}
