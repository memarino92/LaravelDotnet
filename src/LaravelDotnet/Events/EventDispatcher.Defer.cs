namespace LaravelDotnet.Events;

public sealed partial class EventDispatcher
{
    private readonly AsyncLocal<DeferredScope?> activeScope = new();

    public void Defer(Action callback, IEnumerable<string>? names = null) =>
        Defer(() => { callback(); return true; }, names);

    public T Defer<T>(Func<T> callback, IEnumerable<string>? names = null) =>
        DeferAsync(() => Task.FromResult(callback()), names).GetAwaiter().GetResult();

    public Task DeferAsync(Func<Task> callback, IEnumerable<string>? names = null) =>
        DeferAsync(async () => { await callback().ConfigureAwait(false); return true; }, names);

    public async Task<T> DeferAsync<T>(Func<Task<T>> callback, IEnumerable<string>? names = null)
    {
        var previous = activeScope.Value;
        var scope = new DeferredScope(names);
        activeScope.Value = scope;
        try
        {
            var result = await callback().ConfigureAwait(false);
            // Inner scopes deliver immediately, including events raised by their own listeners.
            activeScope.Value = null;
            foreach (var item in scope.Close())
                Invoke(item.Name, item.Payload, item.Halt ? null : [], item.EventType);
            return result;
        }
        finally
        {
            scope.Close();
            activeScope.Value = previous;
        }
    }

    private sealed record PendingEvent(string Name, IReadOnlyList<object?> Payload, Type? EventType, bool Halt);

    private sealed class DeferredScope(IEnumerable<string>? names)
    {
        private readonly HashSet<string>? selected = names?.ToHashSet(StringComparer.Ordinal);
        private readonly Lock gate = new();
        private List<PendingEvent>? pending = [];

        public bool TryEnqueue(string name, IReadOnlyList<object?> payload, Type? eventType, bool halt)
        {
            lock (gate)
            {
                if (pending is null || selected?.Contains(name) == false) return false;
                pending.Add(new(name, payload, eventType, halt));
                return true;
            }
        }

        public IReadOnlyList<PendingEvent> Close()
        {
            lock (gate)
            {
                var entries = pending;
                pending = null;
                return entries is null ? Array.Empty<PendingEvent>() : entries;
            }
        }
    }
}
