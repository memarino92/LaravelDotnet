namespace LaravelDotnet.Support;

/// <summary>A named operation awaiting request or job completion.</summary>
public sealed class DeferredCallback
{
    private readonly Func<ValueTask> callback;

    public DeferredCallback(Action callback, string? name = null, bool always = false)
        : this(Wrap(callback), name, always) { }

    public DeferredCallback(Func<ValueTask> callback, string? name = null, bool always = false)
    {
        ArgumentNullException.ThrowIfNull(callback);
        this.callback = callback;
        Name = name ?? Guid.NewGuid().ToString();
        Always = always;
    }

    public string Name { get; private set; }
    public bool Always { get; private set; }
    public DeferredCallback WithName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        Name = name;
        return this;
    }
    public DeferredCallback RunAlways(bool always = true) { Always = always; return this; }
    public ValueTask InvokeAsync() => callback();

    private static Func<ValueTask> Wrap(Action callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return () => { callback(); return ValueTask.CompletedTask; };
    }
}
