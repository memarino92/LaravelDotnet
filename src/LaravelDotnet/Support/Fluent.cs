using System.Collections;

namespace LaravelDotnet.Support;

public sealed class Fluent : IReadOnlyCollection<KeyValuePair<string, object?>>
{
    private readonly Dictionary<string, object?> attributes = new(StringComparer.Ordinal);

    public Fluent() { }

    public Fluent(IEnumerable<KeyValuePair<string, object?>> attributes) => Fill(attributes);

    public int Count => attributes.Count;
    public bool IsEmpty => Count == 0;

    public object? this[string key]
    {
        get => Value(key);
        set => attributes[key] = Arr.Copy(value);
    }

    public object? Value(string key, object? fallback = null) =>
        attributes.TryGetValue(key, out var value) ? Arr.Copy(value) : fallback;

    public object? Get(string? path, object? fallback = null) =>
        Arr.Copy(Arr.ReadRowPath(attributes, path?.Split('.') ?? [], 0, fallback));

    public Fluent Scope(string? path, object? fallback = null) => new(Arr.Wrap(Get(path, fallback)));

    public Fluent Fill(IEnumerable<KeyValuePair<string, object?>> values)
    {
        var updates = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in values) updates[key] = Arr.Copy(value);
        foreach (var update in updates) attributes[update.Key] = update.Value;
        return this;
    }

    public bool Remove(string key) => attributes.Remove(key);
    public Dictionary<string, object?> ToDictionary() => Arr.CopyMap(attributes);
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => ToDictionary().GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
