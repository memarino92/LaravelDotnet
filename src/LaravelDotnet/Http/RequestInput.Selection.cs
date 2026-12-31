using LaravelDotnet.Support;
using System.Collections;
using System.Globalization;

namespace LaravelDotnet.Http;

public sealed partial class RequestInput
{
    private static readonly object Absent = new();

    public object? this[string key]
    {
        get => Arr.TryGet(state.All, key, out var value) ? Arr.Copy(value) : Arr.Copy(routeParameters.GetValueOrDefault(key));
        set => UpdateKey(key, value, remove: false);
    }

    public bool ContainsKey(string key)
    {
        var fields = new Dictionary<string, object?>(state.All, StringComparer.Ordinal);
        foreach (var pair in routeParameters) fields.TryAdd(pair.Key, pair.Value);
        return Arr.Has(fields, key);
    }

    public void Remove(string key) => UpdateKey(key, null, remove: true);

    private void UpdateKey(string key, object? value, bool remove)
    {
        lock (updateLock)
        {
            var current = state;
            var updated = new Dictionary<string, object?>(useQuery ? current.Query : current.Body, StringComparer.Ordinal);
            if (remove) updated.Remove(key);
            else updated[key] = Arr.Copy(value);
            state = useQuery ? CreateState(updated, current.Body) : CreateState(current.Query, updated);
        }
    }

    public RequestInput Merge(IReadOnlyDictionary<string, object?> values) => Update(values, replace: false, onlyMissing: false);
    public RequestInput MergeIfMissing(IReadOnlyDictionary<string, object?> values) => Update(values, replace: false, onlyMissing: true);
    public RequestInput Replace(IReadOnlyDictionary<string, object?> values) => Update(values, replace: true, onlyMissing: false);

    private RequestInput Update(IReadOnlyDictionary<string, object?> values, bool replace, bool onlyMissing)
    {
        lock (updateLock)
        {
            var current = state;
            var source = useQuery ? current.Query : current.Body;
            var updated = replace ? Arr.CopyMap(values) : new Dictionary<string, object?>(source, StringComparer.Ordinal);
            if (!replace)
                foreach (var (path, value) in values)
                    if (!onlyMissing || !Arr.Has(current.All, path))
                        Arr.SetPath(updated, path, Arr.Copy(value));
            state = useQuery ? CreateState(updated, current.Body) : CreateState(current.Query, updated);
        }
        return this;
    }

    public Dictionary<string, object?> Array() => Arr.CopyMap(combined);

    public Collection Collect() => new(combined);
    public Collection Collect(string path) => new(Input(path));
    public Collection Collect(string[] paths) => new(Only(paths));

    public Fluent Fluent() => new(combined);

    public Fluent Fluent(string key, IReadOnlyDictionary<string, object?>? fallback = null)
    {
        var value = Input(key);
        if (value is null) return fallback is null ? new() : new(fallback);
        if (!Arr.Accessible(value)) throw new ArgumentException($"Input field '{key}' must contain a list or map.");
        return new(Arr.Entries(value));
    }

    public Fluent Fluent(string[] keys) => new(Only(keys));
    public Dictionary<string, object?> Array(string key) => Input(key) is byte[] bytes ? new(StringComparer.Ordinal) { ["0"] = bytes } : Arr.Wrap(Input(key));
    public Dictionary<string, object?> Array(string[] keys) => Only(keys);

    public bool Has(params string[] keys) => keys.Length == 0 || Arr.Has(state.All, keys);
    public bool HasAny(params string[] keys) => Arr.HasAny(state.All, keys);
    public bool Missing(params string[] keys) => !Has(keys);

    public bool Filled(params string[] keys) => keys.All(key => !EmptyInput(key));
    public bool IsNotFilled(params string[] keys) => keys.All(EmptyInput);
    public bool AnyFilled(params string[] keys) => keys.Any(key => !EmptyInput(key));

    public object? WhenHas(string key, Func<object?, object?> callback, Func<object?>? fallback = null) =>
        When(Has(key), key, callback, fallback);

    public object? WhenFilled(string key, Func<object?, object?> callback, Func<object?>? fallback = null) =>
        When(Filled(key), key, callback, fallback);

    public object? WhenMissing(string key, Func<object?, object?> callback, Func<object?>? fallback = null) =>
        When(Missing(key), key, callback, fallback);

    private object? When(bool condition, string key, Func<object?, object?> callback, Func<object?>? fallback)
    {
        if (!condition) return fallback is null ? this : fallback();
        return CallbackResult(callback(Read(state.All, key.Split('.'), null)));
    }

    private object? CallbackResult(object? result) => result switch
        {
            null or false or "" or "0" or ICollection { Count: 0 } => this,
            sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal
                when Convert.ToDouble(result, CultureInfo.InvariantCulture) == 0 => this,
            _ => result
        };

    public Dictionary<string, object?> Only(params string[] keys)
    {
        var all = state.All;
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var key in keys)
        {
            var value = Read(all, key.Split('.'), Absent);
            if (!ReferenceEquals(value, Absent)) Arr.SetPath(result, key, value);
        }
        return result;
    }

    public Dictionary<string, object?> Except(params string[] keys) => Arr.Except(state.All, keys);

    private bool EmptyInput(string key) => Arr.IsEmptyField(Input(key));
}
