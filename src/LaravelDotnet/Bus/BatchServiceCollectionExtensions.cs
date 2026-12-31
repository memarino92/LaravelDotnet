using LaravelDotnet.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LaravelDotnet.Bus;

public static class BatchServiceCollectionExtensions
{
    public static IServiceCollection AddLaravelBatches(this IServiceCollection services)
    {
        services.AddLaravelBus();
        services.TryAddSingleton<BatchCallbackRegistry>();
        services.TryAddSingleton<IBatchCallbackRegistry>(provider => provider.GetRequiredService<BatchCallbackRegistry>());
        services.TryAddScoped(provider => new EventDispatcher(provider));
        services.TryAddScoped<IBatchLookup>(provider => provider.GetRequiredService<IBatchRepository>());
        services.TryAddScoped<BatchTermination>();
        services.TryAddScoped<IBatchTermination>(provider => provider.GetRequiredService<BatchTermination>());
        return services;
    }
}
