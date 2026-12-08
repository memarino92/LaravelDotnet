using System.Globalization;
using static LaravelDotnet.Support.Arr;

namespace LaravelDotnet.Configuration;

public sealed partial class ConfigRepository
{
    private readonly Lock writeLock = new();

    public void Set(string key, object? value)
    {
        ArgumentNullException.ThrowIfNull(key);
        var owned = Copy(value);
        lock (writeLock)
            Publish(key, owned);
    }

    public void SetMany(IEnumerable<KeyValuePair<string, object?>> updates)
    {
        var changes = updates.Select(pair => KeyValuePair.Create(pair.Key, Copy(pair.Value))).ToArray();
        lock (writeLock)
        {
            var next = new Dictionary<string, object?>(items, StringComparer.Ordinal);
            foreach (var (key, value) in changes)
                SetPath(next, key, value);
            items = next;
        }
    }

    public void Unset(string key) => Set(key, null);
    public void Push(string key, object? value) => AddToArray(key, value, prepend: false);
    public void Prepend(string key, object? value) => AddToArray(key, value, prepend: true);

    private void AddToArray(string key, object? value, bool prepend)
    {
        var owned = Copy(value);
        lock (writeLock)
        {
            if (!TryFind(items, key, out var existing) || (!prepend && existing is null))
                existing = System.Array.Empty<object?>();
            object updated = existing switch
            {
                object?[] list => prepend ? list.Prepend(owned).ToArray() : list.Append(owned).ToArray(),
                Dictionary<string, object?> map => ExtendMap(map, owned, prepend),
                _ => throw new InvalidOperationException($"Configuration value for key [{key}] must be a list or map.")
            };
            Publish(key, updated);
        }
    }

    private static Dictionary<string, object?> ExtendMap(Dictionary<string, object?> map, object? value, bool prepend)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        long? last = null;
        if (prepend)
        {
            result["0"] = value;
            last = 0;
        }
        foreach (var (key, item) in map)
        {
            if (long.TryParse(key, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var index)
                && key == index.ToString(CultureInfo.InvariantCulture))
            {
                last = prepend ? checked(last!.Value + 1) : Math.Max(last ?? index, index);
                result[prepend ? last.Value.ToString(CultureInfo.InvariantCulture) : key] = item;
            }
            else
                result[key] = item;
        }
        if (!prepend)
            result[checked((last ?? -1) + 1).ToString(CultureInfo.InvariantCulture)] = value;
        return result;
    }

    private void Publish(string key, object? value)
    {
        var next = new Dictionary<string, object?>(items, StringComparer.Ordinal);
        SetPath(next, key, value);
        items = next;
    }
}
