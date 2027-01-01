using System.Collections.Concurrent;
using System.Text.Json;

namespace LaravelDotnet.Queue;

public delegate object? QueueDeduplicator(string payload, string? queue);
public delegate object? QueueDeduplicatorHandler(IServiceProvider services, JsonElement state, string payload, string? queue);

public interface IQueueDeduplicatorRegistry
{
    object? Invoke(string name, IServiceProvider services, JsonElement state, string payload, string? queue);
}

/// <summary>Application-owned callback names and producer-captured JSON state for durable queue commands.</summary>
public sealed class QueueDeduplicatorRegistry : IQueueDeduplicatorRegistry
{
    private readonly ConcurrentDictionary<string, QueueDeduplicatorHandler> handlers = new(StringComparer.Ordinal);
    public QueueDeduplicatorRegistry Register(string name, QueueDeduplicatorHandler handler)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name); ArgumentNullException.ThrowIfNull(handler);
        handlers[name] = handler; return this;
    }
    public object? Invoke(string name, IServiceProvider services, JsonElement state, string payload, string? queue)
    {
        ArgumentNullException.ThrowIfNull(services);
        return handlers.TryGetValue(name, out var handler) ? handler(services, state, payload, queue)
            : throw new KeyNotFoundException($"Queue deduplicator [{name}] has not been registered.");
    }
}

public static class QueueDeduplicators
{
    public static QueueDeduplicator Named(string name, object? state = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new NamedQueueDeduplicator(name, JsonSerializer.SerializeToElement(state)).Invoke;
    }
}

internal sealed class NamedQueueDeduplicator(string name, JsonElement state)
{
    internal string Name { get; } = name;
    internal JsonElement State { get; } = state;
    public object? Invoke(string payload, string? queue) => throw new InvalidOperationException("A named queue deduplicator requires its queue command's service scope.");
}

internal interface IDurableQueueCallbackCommand { void ValidateDurableCallbacks(); }
