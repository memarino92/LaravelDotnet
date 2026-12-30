using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Auth;

public sealed class AuthenticationManager(IHttpContextAccessor accessor)
{
    private readonly Dictionary<string, AuthenticationGuard> guards = new(StringComparer.Ordinal);

    public AuthenticationGuard Guard(string? scheme = null)
    {
        var key = scheme ?? "";
        if (guards.TryGetValue(key, out var guard)) return guard;
        var context = accessor.HttpContext ?? throw new InvalidOperationException("Authentication guards require an active HTTP request.");
        guard = new AuthenticationGuard(context, scheme);
        guards.Add(key, guard);
        return guard;
    }
}

public static class AuthenticationServiceExtensions
{
    public static IServiceCollection AddLaravelAuthentication(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<AuthenticationManager>();
        return services;
    }
}
