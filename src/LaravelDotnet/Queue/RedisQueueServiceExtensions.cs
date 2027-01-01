using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace LaravelDotnet.Queue;

public static class RedisQueueServiceExtensions
{
    public static IServiceCollection AddLaravelRedisQueue(this IServiceCollection services, Func<IServiceProvider, IConnectionMultiplexer> connection,
        Func<IServiceProvider, IQueueCommandCodec>? codec = null, string name = "redis", RedisQueueOptions? configuration = null, bool makeDefault = true)
    {
        ArgumentNullException.ThrowIfNull(connection); ArgumentException.ThrowIfNullOrWhiteSpace(name); configuration ??= new();
        return services.AddLaravelQueues(options =>
        {
            options.AddConnection(name, provider =>
            {
                provider.GetRequiredService<QueueFailureListener>();
                return new RedisQueue(connection(provider), configuration, codec?.Invoke(provider), provider, provider.GetService<TimeProvider>(), provider.GetRequiredService<LaravelDotnet.Events.EventDispatcher>(), provider.GetRequiredService<IQueueTransactions>());
            }, configuration.DefaultQueue);
            if (makeDefault) options.DefaultConnection = name;
        });
    }
}
