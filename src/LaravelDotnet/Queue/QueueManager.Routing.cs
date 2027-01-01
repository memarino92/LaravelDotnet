using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public sealed partial class QueueManager
{
    private QueueRoutes? routeRegistry;
    private QueueRoutes RouteRegistry
    {
        get { lock (gate) return routeRegistry ??= services.GetService<QueueRoutes>() ?? new QueueRoutes(); }
    }
    public void Route<T>(object? queue = null, object? connection = null) => RouteRegistry.Set<T>(queue, connection);
    public void Route(Type type, object? queue = null, object? connection = null) => RouteRegistry.Set(type, queue, connection);
    public void Route(IReadOnlyDictionary<Type, object?> registrations) => RouteRegistry.Set(registrations);
    public void Forward(object queue, object? to = null, object? connection = null) => RouteRegistry.Forward(queue, to, connection);
    public void Forward(IReadOnlyDictionary<string, object?> registrations, object? connection = null) => RouteRegistry.Forward(registrations, connection);
}
