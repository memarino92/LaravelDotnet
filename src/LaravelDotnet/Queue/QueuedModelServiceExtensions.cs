using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LaravelDotnet.Queue;

public static class QueuedModelServiceExtensions
{
    /// <summary>Resolves application-owned write connections within the executing queue scope.</summary>
    public static IServiceCollection AddLaravelQueuedModels(this IServiceCollection services, Func<IServiceProvider, string?, DbConnection> connectionResolver)
    {
        ArgumentNullException.ThrowIfNull(connectionResolver);
        services.TryAddScoped(provider => new ModelIdentifierRestorer(name => connectionResolver(provider, name)));
        services.Replace(ServiceDescriptor.Scoped<IQueueCommandSerializer, QueueCommandSerializer>());
        return services;
    }
}
