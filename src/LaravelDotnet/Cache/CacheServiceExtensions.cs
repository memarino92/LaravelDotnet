using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LaravelDotnet.Cache;

public static class CacheServiceExtensions
{
    public static IServiceCollection AddLaravelCache(this IServiceCollection services)
    {
        services.TryAddSingleton<ArrayCacheStore>();
        services.TryAddSingleton<CacheRepository>();
        services.TryAddSingleton<CacheStoreRegistry>();
        services.TryAddSingleton<RateLimiter>();
        services.TryAddScoped(provider => provider.GetRequiredService<CacheRepository>().CreateMemoizedStore());
        return services;
    }
}
