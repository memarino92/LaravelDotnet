using LaravelDotnet.Support;

namespace LaravelDotnet.Events;

public sealed record EventContext(string Name, IReadOnlyList<object?> Payload);

/// <summary>Synchronous, in-process event listeners with Laravel propagation semantics.</summary>
public sealed class EventDispatcher
{
    private readonly Lock gate = new();
    private readonly Dictionary<string, List<Func<EventContext, object?>>> exact = new(StringComparer.Ordinal);
    private readonly OrderedDictionary<string, List<Func<EventContext, object?>>> wildcards = new(StringComparer.Ordinal);

    public void Listen(string name, Func<EventContext, object?> listener)
    {
        ArgumentNullException.ThrowIfNull(listener);
        lock (gate)
        {
            var table = Table(name);
            if (!table.TryGetValue(name, out var listeners))
                table[name] = listeners = [];
            listeners.Add(listener);
        }
    }

    public void Listen(string name, Action<EventContext> listener)
    {
        ArgumentNullException.ThrowIfNull(listener);
        Listen(name, message => { listener(message); return null; });
    }

    public bool HasListeners(string name)
    {
        lock (gate)
            return exact.ContainsKey(name) || wildcards.Keys.Any(pattern => Str.Is(pattern, name));
    }

    public void Forget(string name)
    {
        lock (gate)
            Table(name).Remove(name);
    }

    public IReadOnlyList<object?> Dispatch(string name, params object?[] payload)
    {
        var responses = new List<object?>();
        Invoke(name, Array.AsReadOnly(payload.ToArray()), responses);
        return responses;
    }

    public object? Until(string name, params object?[] payload) =>
        Invoke(name, Array.AsReadOnly(payload.ToArray()), responses: null);

    public void Push(string name, params object?[] payload)
    {
        var captured = payload.ToArray();
        Listen(name + "_pushed", _ => { Dispatch(name, captured); });
    }

    public void Flush(string name) => Dispatch(name + "_pushed");

    public void ForgetPushed()
    {
        lock (gate)
        {
            foreach (var name in exact.Keys.Where(key => key.EndsWith("_pushed", StringComparison.Ordinal)).ToArray())
                exact.Remove(name);
        }
    }

    private IDictionary<string, List<Func<EventContext, object?>>> Table(string name) =>
        name.Contains('*') ? wildcards : exact;

    private object? Invoke(string name, IReadOnlyList<object?> payload, List<object?>? responses)
    {
        List<Func<EventContext, object?>> listeners;
        lock (gate)
        {
            listeners = exact.TryGetValue(name, out var registered) ? [.. registered] : [];
            foreach (var (pattern, matches) in wildcards)
                if (Str.Is(pattern, name)) listeners.AddRange(matches);
        }
        var message = new EventContext(name, payload);
        foreach (var listener in listeners)
        {
            var result = listener(message);
            if (responses is null && result is not null) return result;
            if (result is false) break;
            responses?.Add(result);
        }
        return null;
    }
}
