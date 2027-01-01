using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using LaravelDotnet.Events;
using LaravelDotnet.Http;

namespace LaravelDotnet.Support;

public static class DeferredCallbackServiceExtensions
{
    public static IServiceCollection AddLaravelDeferredCallbacks(this IServiceCollection services)
    {
        services.AddLogging();
        services.TryAddScoped(provider => new EventDispatcher(provider));
        services.TryAddScoped(provider => new DeferredCallbackCollection(error =>
            provider.GetRequiredService<ILogger<DeferredCallbackCollection>>().LogError(error, "Deferred callback failed.")));
        services.TryAddScoped<DeferredCallbackCompletion>();
        services.TryAddScoped<HttpApplicationTermination>();
        return services;
    }
}
