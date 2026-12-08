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

    public LazyCollection Map(Func<object?, string, object?> selector) =>
        new(() => this.Select(pair => KeyValuePair.Create(pair.Key, selector(pair.Value, pair.Key))));

    public LazyCollection Map(Func<object?, object?> selector) => Map((value, _) => selector(value));

    public LazyCollection Filter(Func<object?, string, bool> predicate) =>
        new(() => this.Where(pair => predicate(Arr.Copy(pair.Value), pair.Key)));

    public LazyCollection Filter(Func<object?, bool> predicate) => Filter((value, _) => predicate(value));

    public LazyCollection Filter() => Filter(Arr.Truthy);

    public LazyCollection Reject(Func<object?, string, bool> predicate) => Filter((value, key) => !predicate(value, key));

    public LazyCollection Reject(Func<object?, bool> predicate) => Reject((value, _) => predicate(value));

    public LazyCollection Reject() => Reject(Arr.Truthy);

    public LazyCollection Unique(string? path = null, bool strict = false) => Unique(Collection.FieldSelector(path), strict);

    public LazyCollection Unique(Func<object?, string, object?> selector, bool strict = false) =>
        new(() => Collection.SelectOccurrences(this, selector, strict, duplicates: false));

    public LazyCollection Unique(Func<object?, object?> selector, bool strict = false) =>
        Unique((value, _) => selector(value), strict);

    public LazyCollection Take(int count) => new(() => count < 0
        ? Enumerable.TakeLast(this, (int)Math.Min(-(long)count, int.MaxValue))
        : Enumerable.Take(this, count));

    public LazyCollection TapEach(Action<object?, string> callback) => new(() => this.Select(pair =>
    {
        callback(Arr.Copy(pair.Value), pair.Key);
        return pair;
    }));

    public LazyCollection TapEach(Action<object?> callback) => TapEach((value, _) => callback(value));

    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
    {
        foreach (var (key, value) in entries()) yield return KeyValuePair.Create(key, Arr.Copy(value));
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
