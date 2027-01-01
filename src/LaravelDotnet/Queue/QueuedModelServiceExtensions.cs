using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LaravelDotnet.Queue;

public static class QueuedModelServiceExtensions
{
    /// <summary>Resolves application-owned write connections within the executing queue scope.</summary>
    public static IServiceCollection AddLaravelQueuedModels(this IServiceCollection services, Func<IServiceProvider, string?, DbConnection> connectionResolver, LaravelDotnet.Database.Eloquent.MorphMap? morphMap = null)
    {
        ArgumentNullException.ThrowIfNull(connectionResolver);
        services.TryAddScoped(provider => new ModelIdentifierRestorer(name => connectionResolver(provider, name), morphMap));
        services.TryAddSingleton(new ModelIdentifierSerializer(morphMap));
        services.Replace(ServiceDescriptor.Scoped<IQueueCommandSerializer, QueueCommandSerializer>());
        return services;
    }
}
