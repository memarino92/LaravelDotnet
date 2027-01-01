using Amazon.SQS;
using LaravelDotnet.Events;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public static class SqsQueueServiceExtensions
{
    public static IServiceCollection AddLaravelSqsQueue(this IServiceCollection services, Func<IServiceProvider, IAmazonSQS> client,
        Func<IServiceProvider, IQueueCommandCodec>? codec = null, string name = "sqs", string defaultQueue = "default", string prefix = "", string suffix = "",
        bool afterCommit = false, bool makeDefault = true, SqsOverflowOptions? overflow = null)
    {
        ArgumentNullException.ThrowIfNull(client); ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return services.AddLaravelQueues(options =>
        {
            options.AddConnection(name, provider =>
            {
                provider.GetRequiredService<QueueFailureListener>();
                return new SqsQueue(client(provider), defaultQueue, prefix, suffix, afterCommit, provider, codec?.Invoke(provider), provider.GetService<TimeProvider>(), provider.GetRequiredService<EventDispatcher>(), provider.GetRequiredService<IQueueTransactions>(), overflow: overflow);
            }, defaultQueue);
            if (makeDefault) options.DefaultConnection = name;
        });
    }
}
