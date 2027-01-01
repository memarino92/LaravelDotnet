using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace LaravelDotnet.Bus;

public sealed class BusOptions
{
    internal Dictionary<Type, Type> Handlers { get; } = [];
    public QueueRoutes Routes { get; } = new();
    private Func<IServiceProvider, string?, IQueue?>? queueResolver;
    private bool defaultResolver;
    private int resolverPriority;
    public Func<IServiceProvider, string?, IQueue?>? QueueResolver { get => queueResolver; set { queueResolver = value; defaultResolver = false; } }
    internal void SetDefaultQueueResolver(Func<IServiceProvider, string?, IQueue?> resolver, int priority = 0)
    { if (queueResolver is null || defaultResolver && priority >= resolverPriority) { queueResolver = resolver; defaultResolver = true; resolverPriority = priority; } }
    public BusOptions Map<TCommand, THandler>() where THandler : class { Handlers[typeof(TCommand)] = typeof(THandler); return this; }
}

public static class BusServiceCollectionExtensions
{
    public static IServiceCollection AddLaravelBus(this IServiceCollection services, Action<BusOptions>? configure = null)
    {
        services.AddOptions<BusOptions>();
        services.AddLogging();
        services.TryAddSingleton<QueueDeduplicatorRegistry>();
        services.TryAddSingleton<IQueueDeduplicatorRegistry>(provider => provider.GetRequiredService<QueueDeduplicatorRegistry>());
        services.TryAddSingleton<ChainCatchCallbackRegistry>();
        services.TryAddSingleton<IChainCatchCallbackRegistry>(provider => provider.GetRequiredService<ChainCatchCallbackRegistry>());
        services.TryAddScoped<BatchTermination>();
        services.TryAddScoped<IBatchTermination>(provider => provider.GetRequiredService<BatchTermination>());
        if (configure is not null) services.Configure(configure);
        services.TryAddSingleton(provider => provider.GetRequiredService<IOptions<BusOptions>>().Value.Routes);
        services.TryAddScoped(provider =>
        {
            var options = provider.GetRequiredService<IOptions<BusOptions>>().Value;
            return new BusDispatcher(provider, options.QueueResolver is null ? null : connection => options.QueueResolver(provider, connection), provider.GetRequiredService<QueueRoutes>()).Map(options.Handlers);
        });
        return services;
    }
}
