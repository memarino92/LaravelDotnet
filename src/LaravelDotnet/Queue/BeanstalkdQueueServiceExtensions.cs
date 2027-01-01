using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public static class BeanstalkdQueueServiceExtensions
{
    public static IServiceCollection AddLaravelBeanstalkdQueue(this IServiceCollection services, Func<IServiceProvider, IBeanstalkdClient> client,
        Func<IServiceProvider, IQueueCommandCodec>? codec = null, string name = "beanstalkd", BeanstalkdQueueOptions? configuration = null, bool makeDefault = true)
    {
        ArgumentNullException.ThrowIfNull(client); ArgumentException.ThrowIfNullOrWhiteSpace(name); configuration ??= new();
        return services.AddLaravelQueues(options =>
        {
            options.AddConnection(name, provider =>
            {
                provider.GetRequiredService<QueueFailureListener>();
                return new BeanstalkdQueue(client(provider), configuration, codec?.Invoke(provider), provider, provider.GetService<TimeProvider>(), provider.GetRequiredService<LaravelDotnet.Events.EventDispatcher>(), provider.GetRequiredService<IQueueTransactions>());
            }, configuration.DefaultQueue);
            if (makeDefault) options.DefaultConnection = name;
        });
    }
}
