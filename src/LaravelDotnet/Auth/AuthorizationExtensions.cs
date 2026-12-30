using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Auth;

public static class AuthorizationExtensions
{
    public static IServiceCollection AddLaravelAuthorization(this IServiceCollection services,
        Action<IServiceProvider, Gate> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        services.AddHttpContextAccessor();
        services.AddScoped(provider =>
        {
            var accessor = provider.GetRequiredService<IHttpContextAccessor>();
            var gate = new Gate(() => accessor.HttpContext?.User is { } user && user.Identity?.IsAuthenticated == true ? user : null);
            configure(provider, gate);
            return gate;
        });
        return services;
    }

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
