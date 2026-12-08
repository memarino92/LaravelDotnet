using System.Collections;

namespace LaravelDotnet.Support;

public sealed class LazyCollection : IEnumerable<KeyValuePair<string, object?>>
{
    private readonly Func<IEnumerable<KeyValuePair<string, object?>>> entries;

    private LazyCollection(Func<IEnumerable<KeyValuePair<string, object?>>> entries) => this.entries = entries;

    public static LazyCollection Make(object? items = null)
    {
        if (items is LazyCollection lazy) return new LazyCollection(() => lazy);
        var snapshot = new Collection(items);
        return new LazyCollection(() => snapshot);
    }

    public static LazyCollection FromFactory(Func<object?> source) => new(() =>
    {
        var items = source();
        return items is IEnumerable sequence && items is not string
            ? Arr.IterableEntries(sequence) : new Collection(items);
    });

    public Dictionary<string, object?> All()
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in this) result[key] = value;
        return result;
    }

    public Collection Collect() => new(All());

    public LazyCollection Eager() => Make(All());

    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
    {
        foreach (var (key, value) in entries()) yield return KeyValuePair.Create(key, Arr.Copy(value));
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
