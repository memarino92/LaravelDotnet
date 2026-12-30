using System.Globalization;

namespace LaravelDotnet.Database.Eloquent;

public abstract class Model
{
    protected virtual IReadOnlyCollection<string> Fillable => [];
    protected virtual IReadOnlyCollection<string> Guarded => ["*"];
    protected virtual IReadOnlyDictionary<string, string> Casts => new Dictionary<string, string>();

    public bool IsFillable(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        if (Fillable.Contains(key, StringComparer.Ordinal)) return true;
        if (IsGuarded(key)) return false;
        return Fillable.Count == 0 && !key.Contains('.') && !key.StartsWith('_');
    }

    public bool IsGuarded(string key) => Guarded.Contains("*", StringComparer.Ordinal) ||
        Guarded.Contains(key, StringComparer.OrdinalIgnoreCase);

    public Model Fill(IReadOnlyDictionary<string, object?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var totallyGuarded = Fillable.Count == 0 && Guarded.Count == 1 && Guarded.Contains("*");
        foreach (var (key, value) in values)
        {
            if (IsFillable(key)) SetAttribute(key, value);
            else if (totallyGuarded)
                throw new MassAssignmentException($"Add [{key}] to the fillable attributes of [{GetType().Name}].");
        }
        return this;
    }

    private Dictionary<string, object?> attributes = new(StringComparer.Ordinal);
    private Dictionary<string, object?> original = new(StringComparer.Ordinal);
    private Dictionary<string, object?> changes = new(StringComparer.Ordinal);

    public object? this[string key]
    {
        get => GetAttribute(key);
        set => SetAttribute(key, value);
    }

    public object? GetAttribute(string key) => CastAttribute(key, attributes.GetValueOrDefault(key));
    public object? GetOriginal(string key, object? defaultValue = null) =>
        original.TryGetValue(key, out var value) ? CastAttribute(key, value) : defaultValue;
    public IReadOnlyDictionary<string, object?> GetAttributes() => Snapshot(attributes);
    public IReadOnlyDictionary<string, object?> GetOriginal() => Snapshot(original);
    public IReadOnlyDictionary<string, object?> GetChanges() => Snapshot(changes);

    public Model SetAttribute(string key, object? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        attributes[key] = value;
        return this;
    }

    public Model ForceFill(IReadOnlyDictionary<string, object?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        foreach (var (key, value) in values) SetAttribute(key, value);
        return this;
    }

    public Model SetRawAttributes(IReadOnlyDictionary<string, object?> values, bool sync = false)
    {
        ArgumentNullException.ThrowIfNull(values);
        attributes = new(values, StringComparer.Ordinal);
        if (sync) SyncOriginal();
        return this;
    }

    public Model SyncOriginal() { original = new(attributes, StringComparer.Ordinal); return this; }

    public Model SyncOriginalAttribute(string key)
    {
        original[key] = GetAttribute(key);
        return this;
    }

    public IReadOnlyDictionary<string, object?> GetDirty() =>
        attributes.Where(pair => !original.TryGetValue(pair.Key, out var value) ||
            !Equivalent(CastAttribute(pair.Key, pair.Value), CastAttribute(pair.Key, value)))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

    public bool IsDirty(params string[] keys) => ContainsChanges(GetDirty(), keys);
    public bool IsClean(params string[] keys) => !IsDirty(keys);
    public Model SyncChanges() { changes = new(GetDirty(), StringComparer.Ordinal); return this; }
    public bool WasChanged(params string[] keys) => ContainsChanges(changes, keys);

    private object? CastAttribute(string key, object? value)
    {
        if (value is null || !Casts.TryGetValue(key, out var cast)) return value;
        var definition = cast.Split(':', 2);
        return definition[0] switch
        {
            "int" or "integer" => checked((long)decimal.Truncate(Convert.ToDecimal(value, CultureInfo.InvariantCulture))),
            "real" or "float" or "double" => Convert.ToDouble(value, CultureInfo.InvariantCulture),
            "bool" or "boolean" => value switch
            {
                string text => text.Length > 0 && text != "0",
                bool boolean => boolean,
                _ => Convert.ToDecimal(value, CultureInfo.InvariantCulture) != 0
            },
            "string" => value is bool boolean ? (boolean ? "1" : "") : Convert.ToString(value, CultureInfo.InvariantCulture),
            "decimal" => Math.Round(Convert.ToDecimal(value, CultureInfo.InvariantCulture),
                definition.Length == 2 ? int.Parse(definition[1], CultureInfo.InvariantCulture) : 2,
                MidpointRounding.AwayFromZero).ToString("F" + (definition.Length == 2 ? definition[1] : "2"), CultureInfo.InvariantCulture),
            _ => throw new InvalidOperationException($"Unsupported attribute cast [{cast}] for [{key}].")
        };
    }

    private static bool ContainsChanges(IReadOnlyDictionary<string, object?> values, string[] keys) =>
        keys.Length == 0 ? values.Count > 0 : keys.Any(values.ContainsKey);

    private static bool Equivalent(object? current, object? previous)
    {
        if (Equals(current, previous)) return true;
        if (current is null || previous is null) return false;
        var left = Convert.ToString(current, CultureInfo.InvariantCulture);
        var right = Convert.ToString(previous, CultureInfo.InvariantCulture);
        return current is not bool && previous is not bool &&
            decimal.TryParse(left, NumberStyles.Float, CultureInfo.InvariantCulture, out _) &&
            decimal.TryParse(right, NumberStyles.Float, CultureInfo.InvariantCulture, out _) &&
            string.Equals(left, right, StringComparison.Ordinal);
    }

    private static IReadOnlyDictionary<string, object?> Snapshot(Dictionary<string, object?> values) =>
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, object?>(new Dictionary<string, object?>(values, StringComparer.Ordinal));
}
