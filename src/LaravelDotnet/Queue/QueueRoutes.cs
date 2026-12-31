namespace LaravelDotnet.Queue;

public sealed record QueueRoute(string? Connection, string? Queue);

public sealed class QueueRoutes
{
    private readonly object gate = new();
    private readonly Dictionary<Type, QueueRoute> routes = new();
    private readonly Dictionary<string, QueueRoute> forwards = new(StringComparer.Ordinal);
    public QueueRoutes Set<T>(string? queue = null, string? connection = null) => Set(typeof(T), queue, connection);
    public QueueRoutes Set(Type type, string? queue = null, string? connection = null)
    { ArgumentNullException.ThrowIfNull(type); lock (gate) routes[type] = new(connection, queue); return this; }
    public Dictionary<Type, QueueRoute> All() { lock (gate) return new(routes); }
    public QueueRoutes Forward(string queue, string? to = null, string? connection = null)
    { ArgumentNullException.ThrowIfNull(queue); lock (gate) forwards[queue] = new(connection, to); return this; }
    public QueueRoute? GetRoute(object command)
    {
        ArgumentNullException.ThrowIfNull(command);
        lock (gate)
        {
            var type = command.GetType();
            for (var current = type; current is not null; current = current.BaseType)
                if (routes.TryGetValue(current, out var route)) return route;
            foreach (var contract in type.GetInterfaces()) if (routes.TryGetValue(contract, out var route)) return route;
            return null;
        }
    }
    public string? GetConnection(object command)
    {
        if (GetRoute(command) is { } route) return route.Connection;
        lock (gate) return QueueConfiguration.Queue(command) is { } queue && forwards.TryGetValue(queue, out var forward) ? forward.Connection : null;
    }
    public string? GetQueue(object command) => GetRoute(command)?.Queue;
    public string ForwardedQueue(string queue, string? connection = null)
    { lock (gate) return forwards.TryGetValue(queue, out var route) && (route.Connection is null || route.Connection == connection) ? route.Queue ?? queue : queue; }
}
