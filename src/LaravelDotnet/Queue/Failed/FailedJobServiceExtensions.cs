using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using LaravelDotnet.Cache;

namespace LaravelDotnet.Queue.Failed;

public static class FailedJobServiceExtensions
{
    public static IServiceCollection AddLaravelFailedJobs(this IServiceCollection services, Func<IServiceProvider, IFailedJobProvider> factory)
    {
        ArgumentNullException.ThrowIfNull(factory); services.TryAddScoped(factory);
        services.TryAddScoped<FailedJobListing>();
        services.TryAddScoped(provider => new FailedJobMaintenance(provider.GetRequiredService<IFailedJobProvider>(), provider.GetService<TimeProvider>()));
        services.AddLaravelCache();
        services.TryAddSingleton<IBatchRetryMutex>(provider => new ArrayBatchRetryMutex(() => provider.GetRequiredService<CacheStoreRegistry>().Store().Store));
        services.TryAddScoped(provider => new FailedJobRetrier(provider.GetRequiredService<IFailedJobProvider>(), name => provider.GetRequiredService<QueueManager>().Connection(name),
            provider.GetService<LaravelDotnet.Events.EventDispatcher>(), provider, provider.GetService<TimeProvider>()));
        services.TryAddScoped(provider => new BatchFailedJobRetrier(provider.GetRequiredService<LaravelDotnet.Bus.IBatchLookup>(), (id, token) =>
        {
            provider.GetRequiredService<FailedJobRetrier>().Retry(new FailedJobRetryOptions { Ids = [id] }, cancellationToken: token);
            return 0;
        }, provider.GetRequiredService<IBatchRetryMutex>()));
        return services;
    }
}
