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
        services.TryAddScoped(provider =>
        {
            var events = provider.GetRequiredService<EventDispatcher>();
            if (provider.GetService<IServiceProviderIsService>()?.IsService(typeof(Failed.IFailedJobProvider)) == true)
                events.Listen<Queue.Events.JobFailed>(failure => { provider.GetRequiredService<Failed.IFailedJobProvider>().Log(failure.ConnectionName ?? "sync", failure.Job.Queue ?? "default", failure.Job.RawBody, failure.Exception); });
            return new SyncQueue(provider, dispatchAfterCommit, events, provider.GetRequiredService<IQueueTransactions>(), provider.GetRequiredService<IQueueCommandSerializer>(), provider.GetService<TimeProvider>()) { ConnectionName = "sync" };
        });
        services.TryAddKeyedScoped<IQueue>("sync", (provider, _) => provider.GetRequiredService<SyncQueue>());
        services.Configure<BusOptions>(options => options.QueueResolver ??= (provider, connection) => provider.GetRequiredKeyedService<IQueue>(connection ?? "sync"));
        return services;
    }
}
