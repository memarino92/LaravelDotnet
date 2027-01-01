using LaravelDotnet.Bus;
using LaravelDotnet.Cache;
using LaravelDotnet.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LaravelDotnet.Queue;

public static class SyncQueueServiceExtensions
{
    public static IServiceCollection AddLaravelSyncQueue(this IServiceCollection services, bool dispatchAfterCommit = false)
    {
        services.AddLaravelBus();
        services.AddLogging();
        services.TryAddSingleton<IQueueExceptionReporter, LoggerQueueExceptionReporter>();
        services.AddLaravelCache();
        services.TryAddSingleton<UniqueLock>();
        services.TryAddSingleton<DebounceLock>();
        services.TryAddSingleton<IUniqueJobLock>(provider => provider.GetRequiredService<UniqueLock>());
        services.TryAddScoped(provider => new EventDispatcher(provider));
        services.TryAddScoped<QueueDispatchContext>();
        services.TryAddScoped<CallQueuedHandler>();
        services.TryAddSingleton<IQueueCommandSerializer, QueueCommandSerializer>();
        services.TryAddScoped<QueueTransactions>();
        services.TryAddScoped<IQueueTransactions>(provider => provider.GetRequiredService<QueueTransactions>());
        services.TryAddScoped(provider => new SyncQueue(provider, dispatchAfterCommit, provider.GetRequiredService<EventDispatcher>(), provider.GetRequiredService<IQueueTransactions>(), provider.GetRequiredService<IQueueCommandSerializer>(), provider.GetService<TimeProvider>()) { ConnectionName = "sync" });
        services.TryAddKeyedScoped<IQueue>("sync", (provider, _) => provider.GetRequiredService<SyncQueue>());
        services.Configure<BusOptions>(options => options.QueueResolver ??= (provider, connection) => provider.GetRequiredKeyedService<IQueue>(connection ?? "sync"));
        return services;
    }
}
