using LaravelDotnet.Support;

namespace LaravelDotnet.Events;

public sealed record EventContext(string Name, IReadOnlyList<object?> Payload);

/// <summary>Synchronous, in-process event listeners with Laravel propagation semantics.</summary>
public sealed partial class EventDispatcher(IServiceProvider? services = null)
{
    private readonly Lock gate = new();
    private readonly Dictionary<string, List<Func<EventContext, object?>>> exact = new(StringComparer.Ordinal);
    private readonly Dictionary<Type, List<Func<EventContext, object?>>> typed = [];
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

    public void Listen<TEvent>(Func<TEvent, object?> listener) where TEvent : class
    {
        ArgumentNullException.ThrowIfNull(listener);
        lock (gate)
        {
            if (!typed.TryGetValue(typeof(TEvent), out var listeners))
                typed[typeof(TEvent)] = listeners = [];
            listeners.Add(message => listener((TEvent)message.Payload[0]!));
        }
    }

    public void Listen<TEvent>(Action<TEvent> listener) where TEvent : class
    {
        ArgumentNullException.ThrowIfNull(listener);
        Listen<TEvent>(message => { listener(message); return null; });
    }

    public void Forget<TEvent>() where TEvent : class
    {
        lock (gate) typed.Remove(typeof(TEvent));
    }

    /// <summary>Own one typed listener without removing other listeners when its scope ends.</summary>
    public IDisposable Subscribe<TEvent>(Action<TEvent> listener) where TEvent : class
    {
        ArgumentNullException.ThrowIfNull(listener);
        Func<EventContext, object?> callback = message => { listener((TEvent)message.Payload[0]!); return null; };
        lock (gate)
        {
            if (!typed.TryGetValue(typeof(TEvent), out var listeners)) typed[typeof(TEvent)] = listeners = [];
            listeners.Add(callback);
        }
        return new ListenerSubscription(() =>
        {
            lock (gate)
                if (typed.TryGetValue(typeof(TEvent), out var listeners))
                {
                    listeners.Remove(callback);
                    if (listeners.Count == 0) typed.Remove(typeof(TEvent));
                }
        });
    }
    private sealed class ListenerSubscription(Action remove) : IDisposable
    {
        private Action? callback = remove;
        public void Dispose() => Interlocked.Exchange(ref callback, null)?.Invoke();
    }

    public bool HasListeners(string name)
    {
        lock (gate)
            return exact.ContainsKey(name) || MatchesWildcard(name);
    }

    public bool HasWildcardListeners(string name)
    {
        lock (gate) return MatchesWildcard(name);
    }

    private bool MatchesWildcard(string name) => wildcards.Keys.Any(pattern => Str.Is(pattern, name));

    public IReadOnlyList<Func<EventContext, object?>> GetListeners(string name) => ListenerSnapshot(name, null);

    public IReadOnlyList<Func<EventContext, object?>> GetListeners<TEvent>() where TEvent : class =>
        ListenerSnapshot(typeof(TEvent).FullName ?? typeof(TEvent).Name, typeof(TEvent));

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

    public IReadOnlyList<object?> DispatchEvent(object message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var responses = new List<object?>();
        InvokeObject(message, responses);
        return responses;
    }

    public object? UntilEvent(object message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return InvokeObject(message, responses: null);
    }

    private object? InvokeObject(object message, List<object?>? responses)
    {
        var type = message.GetType();
        return Invoke(type.FullName ?? type.Name, Array.AsReadOnly<object?>([message]), responses, type);
    }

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

    private List<Func<EventContext, object?>> ListenerSnapshot(string name, Type? eventType)
    {
        List<Func<EventContext, object?>> listeners;
        lock (gate)
        {
            listeners = exact.TryGetValue(name, out var registered) ? [.. registered] : [];
            if (eventType is not null && typed.TryGetValue(eventType, out var concrete))
                listeners.AddRange(concrete);
            foreach (var (pattern, matches) in wildcards)
                if (Str.Is(pattern, name)) listeners.AddRange(matches);
            if (eventType is not null && typed.Count > 0)
                foreach (var contract in eventType.GetInterfaces())
                    if (typed.TryGetValue(contract, out var implementations)) listeners.AddRange(implementations);
        }
        return listeners;
    }

    private object? Invoke(string name, IReadOnlyList<object?> payload, List<object?>? responses, Type? eventType = null)
    {
        if (activeScope.Value?.TryEnqueue(name, payload, eventType, halt: responses is null) == true)
            return null;
        var message = new EventContext(name, payload);
        foreach (var listener in ListenerSnapshot(name, eventType))
        {
            var result = listener(message);
            if (responses is null && result is not null) return result;
            if (result is false) break;
            responses?.Add(result);
        }
        return null;
    }
}
