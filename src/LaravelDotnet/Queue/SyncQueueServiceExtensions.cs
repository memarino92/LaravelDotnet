using LaravelDotnet.Bus;
using LaravelDotnet.Cache;
using LaravelDotnet.Database;
using LaravelDotnet.Events;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LaravelDotnet.Queue;

public static class SyncQueueServiceExtensions
{
    public static IServiceCollection AddLaravelSyncQueue(this IServiceCollection services, bool dispatchAfterCommit = false)
    {
        services.AddLaravelBus();
        services.AddLaravelDeferredCallbacks();
        services.AddLogging();
        services.TryAddSingleton<IQueueExceptionReporter, LoggerQueueExceptionReporter>();
        services.AddLaravelCache();
        services.TryAddSingleton<UniqueLock>();
        services.TryAddSingleton<DebounceLock>();
        services.TryAddSingleton<IUniqueJobLock>(provider => provider.GetRequiredService<UniqueLock>());
        services.TryAddScoped(provider => new EventDispatcher(provider));
        services.TryAddScoped(provider => new QueueFailureListener(provider, provider.GetRequiredService<EventDispatcher>()));
        services.TryAddScoped<QueueDispatchContext>();
        services.TryAddScoped<CallQueuedHandler>();
        services.TryAddSingleton<QueueHandlerRegistry>();
        services.TryAddSingleton<LostConnectionDetector>();
        services.TryAddSingleton<IQueueCommandSerializer, QueueCommandSerializer>();
        services.TryAddScoped<QueueTransactions>();
        services.TryAddScoped<IQueueTransactions>(provider => provider.GetRequiredService<QueueTransactions>());
        services.TryAddScoped(provider => CreateQueue(provider, dispatchAfterCommit));
        services.TryAddKeyedScoped<IQueue>("sync", (provider, _) => provider.GetRequiredService<SyncQueue>());
        services.Configure<BusOptions>(options => options.SetDefaultQueueResolver((provider, connection) => provider.GetRequiredKeyedService<IQueue>(connection ?? "sync")));
        return services;
    }
    internal static SyncQueue CreateQueue(IServiceProvider provider, bool afterCommit)
    {
        provider.GetRequiredService<QueueFailureListener>();
        return new SyncQueue(provider, afterCommit, provider.GetRequiredService<EventDispatcher>(), provider.GetRequiredService<IQueueTransactions>(), provider.GetRequiredService<IQueueCommandSerializer>(), provider.GetService<TimeProvider>()) { ConnectionName = "sync" };
    }
    internal static DeferredQueue CreateDeferredQueue(IServiceProvider provider, bool afterCommit)
    {
        provider.GetRequiredService<QueueFailureListener>();
        return new DeferredQueue(provider, provider.GetRequiredService<DeferredCallbackCollection>(), afterCommit,
            provider.GetRequiredService<EventDispatcher>(), provider.GetRequiredService<IQueueTransactions>(), provider.GetRequiredService<IQueueCommandSerializer>(), provider.GetService<TimeProvider>()) { ConnectionName = "deferred" };
    }
}
