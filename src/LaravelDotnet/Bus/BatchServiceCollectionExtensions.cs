using LaravelDotnet.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LaravelDotnet.Bus;

public static class BatchServiceCollectionExtensions
{
    public static IServiceCollection AddLaravelBatches(this IServiceCollection services)
    {
        services.AddLaravelBus();
        services.Configure<Microsoft.AspNetCore.Http.Json.JsonOptions>(options =>
        { if (!options.SerializerOptions.Converters.Any(converter => converter is BatchJsonConverter)) options.SerializerOptions.Converters.Add(new BatchJsonConverter()); });
        services.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(options =>
        { if (!options.JsonSerializerOptions.Converters.Any(converter => converter is BatchJsonConverter)) options.JsonSerializerOptions.Converters.Add(new BatchJsonConverter()); });
        services.TryAddSingleton<BatchCallbackRegistry>();
        services.TryAddSingleton<IBatchCallbackRegistry>(provider => provider.GetRequiredService<BatchCallbackRegistry>());
        services.TryAddScoped(provider => new EventDispatcher(provider));
        services.TryAddScoped<IBatchLookup>(provider => provider.GetRequiredService<IBatchRepository>());
        services.TryAddScoped(provider => new BatchHistoryPruner(provider.GetRequiredService<IBatchRepository>(), provider.GetService<TimeProvider>()));
        services.TryAddScoped<BatchTermination>();
        services.TryAddScoped<IBatchTermination>(provider => provider.GetRequiredService<BatchTermination>());
        return services;
    }
}
