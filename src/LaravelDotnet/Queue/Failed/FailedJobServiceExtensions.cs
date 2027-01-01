using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LaravelDotnet.Queue.Failed;

public static class FailedJobServiceExtensions
{
    public static IServiceCollection AddLaravelFailedJobs(this IServiceCollection services, Func<IServiceProvider, IFailedJobProvider> factory)
    {
        ArgumentNullException.ThrowIfNull(factory); services.TryAddScoped(factory);
        services.TryAddScoped(provider => new FailedJobRetrier(provider.GetRequiredService<IFailedJobProvider>(), name => provider.GetRequiredService<QueueManager>().Connection(name),
            provider.GetService<LaravelDotnet.Events.EventDispatcher>(), provider, provider.GetService<TimeProvider>()));
        return services;
    }
}
