using System.Collections;

namespace LaravelDotnet.Support;

public class Collection : IReadOnlyCollection<KeyValuePair<string, object?>>
{
    private readonly Dictionary<string, object?> items;

    public Collection(object? items = null)
    {
        this.items = items switch
        {
            IEnumerable sequence when items is not string => Arr.CopyMap(Arr.IterableEntries(sequence)),
            null or string or decimal => Arr.Wrap(items),
            _ when items.GetType().IsPrimitive || items.GetType().IsEnum => Arr.Wrap(items),
            _ => new Fluent(items).ToDictionary()
        };
    }

    public static Collection Make(object? items = null) => new(items);
    public int Count => items.Count;
    public bool IsEmpty => Count == 0;
    public bool IsNotEmpty => Count != 0;
    public Dictionary<string, object?> All() => Arr.CopyMap(items);

    public Collection Map(Func<object?, string, object?> transform) =>
        new(this.Select(pair => KeyValuePair.Create(pair.Key, transform(pair.Value, pair.Key))));

    public Collection Map(Func<object?, object?> transform) => Map((value, _) => transform(value));

    public Collection Filter(Func<object?, string, bool> predicate) =>
        new(this.Where(pair => predicate(pair.Value, pair.Key)));

    public Collection Filter(Func<object?, bool> predicate) => Filter((value, _) => predicate(value));

    public Collection Filter() => Filter(Arr.Truthy);

    public Collection Values() => new(items.Values);

    public Collection Keys() => new(items.Keys);

    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() =>
        items.Select(pair => KeyValuePair.Create(pair.Key, Arr.Copy(pair.Value))).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
