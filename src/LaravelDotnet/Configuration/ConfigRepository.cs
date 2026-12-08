using System.Collections;
using System.Globalization;

namespace LaravelDotnet.Configuration;

/// <summary>Stores Laravel configuration with case-sensitive keys and dotted path lookup.</summary>
public sealed partial class ConfigRepository
{
    private volatile Dictionary<string, object?> items;

    public ConfigRepository(IReadOnlyDictionary<string, object?>? items = null)
    {
        this.items = items is null ? new(StringComparer.Ordinal) : CopyMap(items);
    }

    public object? this[string key]
    {
        get => Get(key);
        set => Set(key, value);
    }

    public bool Has(string key) => TryFind(items, key, out _);

    public object? Get(string key, object? defaultValue = null)
        => TryFind(items, key, out var value) ? Copy(value) : defaultValue;

    public object? GetOrElse(string key, Func<object?> defaultFactory)
        => TryFind(items, key, out var value) ? Copy(value) : defaultFactory();

    public T GetValue<T>(string key) => Require<T>(key, Get(key));

    public T GetValue<T>(string key, T defaultValue) => Require<T>(key, Get(key, defaultValue));

    public Dictionary<string, object?> GetMany(IEnumerable<string> keys)
        => GetMany(keys.Select(key => KeyValuePair.Create<string, object?>(key, null)));

    public Dictionary<string, object?> GetMany(IEnumerable<KeyValuePair<string, object?>> defaults)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        var snapshot = items;
        foreach (var (key, fallback) in defaults)
            result[key] = TryFind(snapshot, key, out var value) ? Copy(value) : fallback;
        return result;
    }

    public Dictionary<string, object?> All() => CopyMap(items);

    private static bool TryFind(Dictionary<string, object?> items, string key, out object? value)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (items.TryGetValue(key, out value))
            return true;

        value = items;
        foreach (var segment in key.Split('.'))
        {
            if (value is Dictionary<string, object?> map && map.TryGetValue(segment, out value))
                continue;
            if (value is object?[] list && TryIndex(segment, out var index) && index < list.Length)
            {
                value = list[index];
                continue;
            }
            value = null;
            return false;
        }
        return true;
    }

    private static bool TryIndex(string key, out int index)
        => int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out index)
            && key == index.ToString(CultureInfo.InvariantCulture);

    private static T Require<T>(string key, object? value) => value is T typed ? typed :
        throw new InvalidOperationException($"Configuration value for key [{key}] must be {typeof(T).Name}, {value?.GetType().Name ?? "null"} given.");

    private static Dictionary<string, object?> CopyMap(IEnumerable<KeyValuePair<string, object?>> map)
        => map.ToDictionary(pair => pair.Key, pair => Copy(pair.Value), StringComparer.Ordinal);

    private static object? Copy(object? value)
    {
        if (value is IReadOnlyDictionary<string, object?> map)
            return CopyMap(map);
        if (value is IDictionary dictionary)
        {
            var copy = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (DictionaryEntry entry in dictionary)
                copy.Add(Convert.ToString(entry.Key, CultureInfo.InvariantCulture)!, Copy(entry.Value));
            return copy;
        }
        return value is IList list ? list.Cast<object?>().Select(Copy).ToArray() : value;
    }
}
