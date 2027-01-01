namespace LaravelDotnet.Queue;

/// <summary>Hidden metadata copied independently of queued command restoration.</summary>
public sealed class QueueDispatchContext
{
    private readonly Dictionary<string, object?> hidden = new(StringComparer.Ordinal);
    public void AddHidden(string key, object? value) => hidden[key] = value;
    public object? GetHidden(string key) => hidden.GetValueOrDefault(key);
    public void ForgetHidden(params string[] keys) { foreach (var key in keys) hidden.Remove(key); }
    public T Run<T>(IReadOnlyDictionary<string, object?> values, Func<T> callback)
    {
        var previous = CaptureHidden();
        try
        {
            hidden.Clear(); foreach (var entry in values) hidden[entry.Key] = entry.Value;
            return callback();
        }
        finally { hidden.Clear(); foreach (var entry in previous) hidden[entry.Key] = entry.Value; }
    }
    public Dictionary<string, object?> CaptureHidden() => new(hidden, StringComparer.Ordinal);
}
