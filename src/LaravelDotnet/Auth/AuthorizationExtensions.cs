using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Authentication;

namespace LaravelDotnet.Auth;

public static class AuthorizationExtensions
{
    public static RouteHandlerBuilder WithAuthentication(this RouteHandlerBuilder route, params string[] schemes)
    {
        var names = schemes.Length == 0 ? new string?[] { null } : schemes.Cast<string?>().ToArray();
        return route.AddEndpointFilter(async (invocation, next) =>
        {
            var context = invocation.HttpContext;
            var manager = context.RequestServices.GetRequiredService<AuthenticationManager>();
            foreach (var scheme in names)
            {
                var principal = await manager.Guard(scheme).UserAsync();
                if (principal is null) continue;
                context.User = principal;
                manager.ShouldUse(scheme);
                return await next(invocation);
            }
            await context.ChallengeAsync(names[0]);
            return Results.Empty;
        });
    }

    public static IServiceCollection AddLaravelAuthorization(this IServiceCollection services,
        Action<IServiceProvider, Gate> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        services.AddHttpContextAccessor();
        services.AddScoped(provider =>
        {
            var accessor = provider.GetRequiredService<IHttpContextAccessor>();
            var gate = new Gate(() => accessor.HttpContext?.User is { } user && user.Identity?.IsAuthenticated == true ? user : null,
                provider.GetService<LaravelDotnet.Events.EventDispatcher>());
            configure(provider, gate);
            return gate;
        });
        return services;
    }

    public static RouteHandlerBuilder WithAbility(this RouteHandlerBuilder route, Enum ability,
        Func<EndpointFilterInvocationContext, object?[]>? arguments = null) =>
        route.WithAbility(Gate.AbilityName(ability), arguments);

    public static RouteHandlerBuilder WithAbility(this RouteHandlerBuilder route, string ability,
        Func<EndpointFilterInvocationContext, object?[]>? arguments = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(ability);
        return route.AddEndpointFilter((invocation, next) =>
        {
            var gate = invocation.HttpContext.RequestServices.GetRequiredService<Gate>();
            var response = gate.Inspect(ability, arguments?.Invoke(invocation) ?? []);
            return response.Allowed ? next(invocation) : ValueTask.FromResult<object?>(
                Results.Problem(statusCode: response.Status ?? 403,
                    detail: response.Message ?? "This action is unauthorized."));
        });
    }
}
