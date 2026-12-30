using System.Collections;
using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Support;

/// <summary>A detached container of validated values with Laravel data access and selection helpers.</summary>
public sealed class ValidatedInput : IReadOnlyCollection<KeyValuePair<string, object?>>, IArrayable, IJsonable
{
    private readonly Fluent data;
    private long? highestNumericKey;

    public ValidatedInput() : this([]) { }

    public ValidatedInput(IEnumerable<KeyValuePair<string, object?>> input)
    {
        data = new Fluent(input);
        foreach (var key in Keys()) TrackNumericKey(key);
    }

    public int Count => data.Count;
    public bool IsEmpty => data.IsEmpty;
    public string[] Keys() => data.Select(pair => pair.Key).ToArray();

    public object? this[string? key]
    {
        get => Input(key);
        set
        {
            if (key is null) Append(value);
            else { data[key] = value; TrackNumericKey(key); }
        }
    }

    public object? Input(string? key = null, object? fallback = null) => data.Get(key, fallback);

    public Dictionary<string, object?> All(params string[] keys)
    {
        var values = data.ToDictionary();
        if (keys.Length == 0) return values;
        var selected = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var key in keys) Arr.SetPath(selected, key, Arr.Copy(Arr.Get(values, key)));
        return selected;
    }

    public Dictionary<string, object?> Only(params string[] keys) => data.Only(keys);
    public Dictionary<string, object?> Except(params string[] keys) => data.Except(keys);

    /// <summary>Returns a new container using shallow array-merge semantics, renumbering numeric root keys.</summary>
    public ValidatedInput Merge(IReadOnlyDictionary<string, object?> values) => new(Arr.Collapse(new object[] { All(), values }));

    public bool ContainsKey(string key) => data.Has(key);
    public bool Remove(string key) => data.Remove(key);

    public ValidatedInput Append(object? value)
    {
        var next = checked((highestNumericKey ?? -1) + 1);
        data[next.ToString(CultureInfo.InvariantCulture)] = value;
        highestNumericKey = next;
        return this;
    }

    private void TrackNumericKey(string key)
    {
        if (Arr.TryNumericKey(key, out var number) && (highestNumericKey is null || number > highestNumericKey))
            highestNumericKey = number;
    }

    public bool Has(params string[] keys) => data.Has(keys);
    public bool Exists(params string[] keys) => Has(keys);
    public bool HasAny(params string[] keys) => data.HasAny(keys);
    public bool Missing(params string[] keys) => data.Missing(keys);
    public bool Filled(params string[] keys) => data.Filled(keys);
    public bool IsNotFilled(params string[] keys) => data.IsNotFilled(keys);
    public bool AnyFilled(params string[] keys) => data.AnyFilled(keys);

    public object? WhenHas(string key, Func<object?, object?> callback, Func<object?>? fallback = null) =>
        CallbackResult(data.WhenHas(key, callback, fallback));
    public object? WhenFilled(string key, Func<object?, object?> callback, Func<object?>? fallback = null) =>
        CallbackResult(data.WhenFilled(key, callback, fallback));
    public object? WhenMissing(string key, Func<object?, object?> callback, Func<object?>? fallback = null) =>
        CallbackResult(data.WhenMissing(key, callback, fallback));
    private object? CallbackResult(object? result) => ReferenceEquals(result, data) ? this : result;

    public string String(string key, string? fallback = null, bool strict = false) => data.String(key, fallback, strict);
    public string Str(string key, string? fallback = null, bool strict = false) => String(key, fallback, strict);
    public bool? Boolean(string key, bool? fallback = false, bool strict = false) => data.Boolean(key, fallback, strict);
    public long? Integer(string key, long? fallback = 0, bool strict = false) => data.Integer(key, fallback, strict);
    public double? Float(string key, double? fallback = 0, bool strict = false) => data.Float(key, fallback, strict);
    public double Clamp(string key, double min, double max, double fallback = 0) => data.Clamp(key, min, max, fallback);
    public Guid? Uuid(string key) => data.Uuid(key);
    public Ulid? Ulid(string key) => data.Ulid(key);

    public string StringOrElse(string key, Func<string?> fallback, bool strict = false) => data.StringOrElse(key, fallback, strict);
    public bool? BooleanOrElse(string key, Func<bool?> fallback, bool strict = false) => data.BooleanOrElse(key, fallback, strict);
    public long? IntegerOrElse(string key, Func<long?> fallback, bool strict = false) => data.IntegerOrElse(key, fallback, strict);
    public double? FloatOrElse(string key, Func<double?> fallback, bool strict = false) => data.FloatOrElse(key, fallback, strict);

    public T? Enum<T>(string key, T? fallback = null) where T : struct, Enum => data.Enum(key, fallback);
    public T? Enum<T>(string key, Func<T?> fallback) where T : struct, Enum => data.Enum(key, fallback);
    public Dictionary<string, T> Enums<T>(string key) where T : struct, Enum => data.Enums<T>(key);
    public object? WhenEnum<T>(string key, Func<T, object?> callback, Func<object?>? fallback = null) where T : struct, Enum =>
        CallbackResult(data.WhenEnum(key, callback, fallback));

    public Dictionary<string, object?> Array() => All();
    public Dictionary<string, object?> Array(string key) => data.Array(key);
    public Dictionary<string, object?> Array(string[] keys) => Only(keys);
    public Collection Collect() => data.Collect();
    public Collection Collect(string key) => data.Collect(key);
    public Collection Collect(string[] keys) => data.Collect(keys);
    public object? File(string key, object? fallback = null) => Input(key) is IFormFile file ? file : fallback;

    public Dictionary<string, object?> ToDictionary() => All();
    object IArrayable.ToArrayValue() => All();
    public string ToJson(JsonSerializerOptions? options = null) => data.ToJson(options);
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => data.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
