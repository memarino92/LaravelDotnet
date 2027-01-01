namespace LaravelDotnet.Support;

/// <summary>A scope-owned callback collection. Register and drain it sequentially within its owning scope.</summary>
public sealed class DeferredCallbackCollection(Action<Exception> report)
{
    private readonly List<(int Index, DeferredCallback Callback)> callbacks = [];
    private int nextIndex;
    private bool invoking;
    private readonly Action<Exception> report = report ?? throw new ArgumentNullException(nameof(report));

    public int Count { get { ForgetDuplicates(); return callbacks.Count; } }
    public DeferredCallback First => callbacks[0].Callback;
    public DeferredCallback this[int index]
    {
        get { ForgetDuplicates(); return callbacks.First(item => item.Index == index).Callback; }
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            var position = callbacks.FindIndex(item => item.Index == index);
            if (position >= 0) callbacks[position] = (index, value);
            else callbacks.Add((index, value));
            nextIndex = Math.Max(nextIndex, checked(index + 1));
        }
    }

    public DeferredCallback Defer(Action callback, string? name = null, bool always = false) => Add(new DeferredCallback(callback, name, always));
    public DeferredCallback Defer(Func<ValueTask> callback, string? name = null, bool always = false) => Add(new DeferredCallback(callback, name, always));
    public DeferredCallback Add(DeferredCallback callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        callbacks.Add((nextIndex++, callback));
        return callback;
    }
    public void Forget(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        callbacks.RemoveAll(item => item.Callback.Name == name);
        Reindex();
    }
    public bool ContainsIndex(int index) { ForgetDuplicates(); return callbacks.Any(item => item.Index == index); }
    public void RemoveAt(int index) { ForgetDuplicates(); callbacks.RemoveAll(item => item.Index == index); }

    public ValueTask InvokeAsync() => InvokeWhenAsync();
    public async ValueTask InvokeWhenAsync(Func<DeferredCallback, bool>? when = null)
    {
        if (invoking) return;
        invoking = true;
        when ??= static _ => true;
        try
        {
            while (callbacks.Count > 0)
            {
                ForgetDuplicates();
                // Snapshot the current pass: additions are drained on the next pass.
                var pass = callbacks.ToArray();
                foreach (var (index, callback) in pass)
                {
                    if (when(callback))
                    {
                        try { await callback.InvokeAsync().ConfigureAwait(false); }
                        catch (Exception error) when (error is not OutOfMemoryException) { report(error); }
                    }
                    callbacks.RemoveAll(item => item.Index == index);
                }
            }
        }
        finally { invoking = false; }
    }

    private void ForgetDuplicates()
    {
        var names = new List<string>();
        for (var index = callbacks.Count - 1; index >= 0; index--)
            if (names.Any(name => Arr.ValuesEqual(name, callbacks[index].Callback.Name, strict: false))) callbacks.RemoveAt(index);
            else names.Add(callbacks[index].Callback.Name);
        Reindex();
    }

    private void Reindex()
    {
        for (var index = 0; index < callbacks.Count; index++) callbacks[index] = (index, callbacks[index].Callback);
        nextIndex = callbacks.Count;
    }
}
