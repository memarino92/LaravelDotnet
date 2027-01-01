using System.Data.Common;
using LaravelDotnet.Bus;
using LaravelDotnet.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace LaravelDotnet.Queue;

public static class QueueManagerServiceExtensions
{
    public static IServiceCollection AddLaravelQueues(this IServiceCollection services, Action<QueueManagerOptions>? configure = null)
    {
        services.AddLaravelSyncQueue(); services.AddOptions<QueueManagerOptions>();
        services.TryAddScoped<LaravelDotnet.Database.DatabaseConnectionRegistry>();
        services.Configure<QueueManagerOptions>(options =>
        {
            options.Connectors.TryAdd("sync", (provider, settings) => SyncQueueServiceExtensions.CreateQueue(provider, LaravelDotnet.Support.Arr.Truthy(settings.GetValueOrDefault("after_commit"))));
            options.Connectors.TryAdd("null", (provider, _) => new NullQueue(provider.GetService<TimeProvider>()));
            options.Connectors.TryAdd("deferred", (provider, settings) => SyncQueueServiceExtensions.CreateDeferredQueue(provider, LaravelDotnet.Support.Arr.Truthy(settings.GetValueOrDefault("after_commit"))));
            if (!options.Connections.ContainsKey("sync")) options.ConfigureConnection("sync", "sync");
            if (!options.Connections.ContainsKey("deferred")) options.ConfigureConnection("deferred", "deferred");
        });
        if (configure is not null) services.Configure(configure);
        services.TryAddScoped(provider => new QueueManager(provider, provider.GetRequiredService<IOptions<QueueManagerOptions>>().Value, provider.GetRequiredService<EventDispatcher>()));
        services.TryAddScoped<IQueue>(provider => provider.GetRequiredService<QueueManager>());
        services.TryAddScoped<QueueClearer>();
        services.TryAddScoped(provider => new QueueWorkCommand(provider.GetRequiredService<Worker>(), provider.GetRequiredService<QueueManager>(),
            provider.GetRequiredService<EventDispatcher>(), provider.GetRequiredService<LaravelDotnet.Cache.CacheRepository>(), provider.GetService<TimeProvider>()));
        services.TryAddScoped<QueueProcessingControls>();
        services.TryAddScoped(provider => new QueueMonitor(provider.GetRequiredService<QueueManager>(), provider.GetRequiredService<EventDispatcher>(), provider.GetService<TimeProvider>()));
        services.TryAddScoped(provider => new QueueWorkerRestarter(provider.GetRequiredService<Worker>(), provider.GetRequiredService<LaravelDotnet.Cache.CacheRepository>(), provider.GetService<TimeProvider>()));
        services.TryAddScoped(provider => { provider.GetRequiredService<QueueFailureListener>(); var worker = new Worker(provider, provider.GetRequiredService<QueueManager>(), provider.GetRequiredService<EventDispatcher>(), provider.GetRequiredService<IQueueExceptionReporter>(), provider.GetService<TimeProvider>()); worker.SetDatabaseConnections(provider.GetRequiredService<LaravelDotnet.Database.DatabaseConnectionRegistry>()); worker.SetCache(provider.GetRequiredService<LaravelDotnet.Cache.CacheRepository>()); return worker; });
        services.Configure<BusOptions>(options => options.SetDefaultQueueResolver((provider, connection) => provider.GetRequiredService<QueueManager>().Connection(connection), priority: 1));
        return services;
    }
    public static IServiceCollection AddLaravelDatabaseQueue(this IServiceCollection services, Func<IServiceProvider, DbConnection> connection,
        Func<IServiceProvider, IQueueCommandCodec> codec, string name = "database", string table = "jobs", string defaultQueue = "default", int retryAfter = 60, bool afterCommit = false, bool makeDefault = true)
    {
        ArgumentNullException.ThrowIfNull(connection); ArgumentNullException.ThrowIfNull(codec); ArgumentException.ThrowIfNullOrWhiteSpace(name);
        services.AddLaravelQueues(options =>
        {
            options.AddConnection(name, provider =>
            {
                provider.GetRequiredService<QueueFailureListener>();
                var storage = connection(provider); provider.GetRequiredService<LaravelDotnet.Database.DatabaseConnectionRegistry>().Register(storage);
                return new DatabaseQueue(storage, table, defaultQueue, provider.GetService<TimeProvider>(), retryAfter, provider.GetRequiredService<EventDispatcher>(), codec(provider),
                    afterCommit, provider.GetRequiredService<IQueueTransactions>(), provider);
            }, defaultQueue);
            if (makeDefault) options.DefaultConnection = name;
        });
        services.TryAddKeyedScoped<IQueue>(name, (provider, _) => provider.GetRequiredService<QueueManager>().Connection(name));
        return services;
    }
}
