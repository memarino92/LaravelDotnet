namespace LaravelDotnet.Queue;

public sealed record QueueRoute(string? Connection, string? Queue);

public sealed class QueueRoutes
{
    private readonly object gate = new();
    private readonly Dictionary<Type, QueueRoute> routes = new();
    private readonly Dictionary<string, QueueRoute> forwards = new(StringComparer.Ordinal);
    public QueueRoutes Set<T>(object? queue = null, object? connection = null) => Set(typeof(T), queue, connection);
    public QueueRoutes Set(Type type, object? queue = null, object? connection = null)
    { ArgumentNullException.ThrowIfNull(type); lock (gate) routes[type] = new(QueueOption.Optional(connection), QueueOption.Optional(queue)); return this; }
    /// <summary>Register queue names, QueueRoute values, or connection/queue pairs keyed by command type.</summary>
    public QueueRoutes Set(IReadOnlyDictionary<Type, object?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        foreach (var (type, value) in values)
        {
            if (value is QueueRoute route) Set(type, route.Queue, route.Connection);
            else if (value is object?[] pair && pair.Length == 2) Set(type, pair[1], pair[0]);
            else Set(type, value);
        }
        return this;
    }
    public QueueRoutes Forward(IReadOnlyDictionary<string, object?> values, object? connection = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        foreach (var (queue, destination) in values) Forward(queue, destination, connection);
        return this;
    }
    public Dictionary<Type, QueueRoute> All() { lock (gate) return new(routes); }
    public QueueRoutes Forward(object queue, object? to = null, object? connection = null)
    { ArgumentNullException.ThrowIfNull(queue); lock (gate) forwards[QueueOption.Required(queue)] = new(QueueOption.Optional(connection), QueueOption.Optional(to)); return this; }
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
