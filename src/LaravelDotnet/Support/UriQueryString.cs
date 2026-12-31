using System.Text;

namespace LaravelDotnet.Support;

public sealed class UriQueryString : IArrayable
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly UriValue uri;
    public UriQueryString(UriValue uri) { ArgumentNullException.ThrowIfNull(uri); this.uri = uri; }
    public string Value() => uri.RawQuery ?? "";
    public override string ToString() => Value();
    public byte[] DecodeUtf8() => UriQueryCodec.Decode(Encoding.ASCII.GetBytes(Value()));
    public string Decode() => Utf8.GetString(DecodeUtf8());
    public PhpValueArray ToArrayUtf8() => UriQueryCodec.Parse(Value());
    public Dictionary<string, object?> ToArray() => UriQueryCodec.TextArray(ToArrayUtf8());
    public Dictionary<string, object?> All() => ToArray();
    public Dictionary<string, object?> All(string? key, params string[] more) => key is null or "" or "0" ? ToArray() : Select([key, .. more]);
    public Dictionary<string, object?> All(IEnumerable<string> keys)
    {
        var selected = keys.ToArray(); return selected.Length == 0 ? ToArray() : Select(selected);
    }
    private Dictionary<string, object?> Select(IEnumerable<string> keys)
    {
        var source = ToArray(); var selected = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var key in keys) Arr.SetPath(selected, key, Arr.Get(source, key));
        return selected;
    }
    public object? Get(string? key = null, object? fallback = null) => UriQueryCodec.TextValue(GetUtf8(key, fallback));
    public object? GetUtf8(string? key = null, object? fallback = null) => Read(ToArrayUtf8(), key?.Split('.') ?? [], 0, fallback);
    private static object? Read(object? value, string[] path, int index, object? fallback)
    {
        if (index == path.Length) return value;
        var segment = path[index];
        if (value is not PhpValueArray array)
        {
            if (segment is "{first}" or "{last}") throw new ArgumentException("Items cannot be represented by a scalar value.");
            return fallback is Func<object?> factory ? factory() : fallback;
        }
        if (segment == "*")
        {
            var result = new PhpValueArray();
            foreach (var entry in array)
            {
                var child = Read(entry.Value, path, index + 1, null);
                if (path.Skip(index + 1).Contains("*"))
                {
                    if (child is PhpValueArray nested)
                        foreach (var item in nested) if (item.Key is long) result.Append(item.Value); else result[item.Key] = item.Value;
                }
                else result.Append(child);
            }
            return result;
        }
        object key = segment;
        if (segment is "\\*" or "\\{first}" or "\\{last}") key = segment[1..];
        if (segment is "{first}" or "{last}")
        {
            if (array.Count == 0) return fallback is Func<object?> empty ? empty() : fallback;
            key = segment == "{first}" ? array.First().Key : array.Last().Key;
        }
        return array.TryGetValue(key, out var next) ? Read(next, path, index + 1, fallback) : fallback is Func<object?> missing ? missing() : fallback;
    }
    private static bool Has(PhpValueArray data, string key)
    {
        if (data.ContainsKey(key)) return true;
        object? current = data;
        foreach (var segment in key.Split('.'))
        {
            if (current is not PhpValueArray array || !array.TryGetValue(segment, out current)) return false;
        }
        return true;
    }
    public bool Has(params string[] keys) { var data = ToArrayUtf8(); return keys.All(key => Has(data, key)); }
    public bool Exists(params string[] keys) => Has(keys);
    public bool Missing(params string[] keys) => !Has(keys);
    public bool HasAny(params string[] keys) { var data = ToArrayUtf8(); return keys.Any(key => Has(data, key)); }
    private bool Empty(string key) => Arr.IsEmptyField(Scalar(Get(key)));
    public bool Filled(params string[] keys) => keys.All(key => !Empty(key));
    public bool IsNotFilled(params string[] keys) => keys.All(Empty);
    public bool AnyFilled(params string[] keys) => keys.Any(key => !Empty(key));
    public object? WhenHas(string key, Func<object?, object?> callback, Func<object?>? fallback = null) => When(Has(key), key, callback, fallback);
    public object? WhenFilled(string key, Func<object?, object?> callback, Func<object?>? fallback = null) => When(Filled(key), key, callback, fallback);
    public object? WhenMissing(string key, Func<object?, object?> callback, Func<object?>? fallback = null) => When(Missing(key), key, callback, fallback);
    private object? When(bool matches, string key, Func<object?, object?> callback, Func<object?>? fallback)
    {
        if (!matches) return fallback is null ? this : fallback();
        var value = callback(Get(key));
        return Arr.Truthy(value) ? value : this;
    }
    private static object? Scalar(object? value) => value is byte[] bytes ? Encoding.Latin1.GetString(bytes) : value;
    public Stringable String(string key, object? fallback = null, bool strict = false)
    {
        var value = Get(key, fallback);
        if (value is byte[] bytes) return new(bytes.AsSpan());
        return new(DataString.Read(value, strict) ?? (fallback is Func<object?> factory ? factory() : fallback));
    }
    public Stringable Str(string key, object? fallback = null, bool strict = false) => String(key, fallback, strict);
    public long? Integer(string key, long? fallback = 0, bool strict = false) => DataNumber.Integer(Scalar(Get(key, fallback)), fallback, strict);
    public double? Float(string key, double? fallback = 0, bool strict = false) => DataNumber.Float(Scalar(Get(key, fallback)), fallback, strict);
    public long? IntegerOrElse(string key, Func<long?> fallback, bool strict = false)
    {
        var value = Get(key, new Func<object?>(() => fallback()));
        return DataNumber.Integer(Scalar(value), null, strict) ?? fallback();
    }
    public double? FloatOrElse(string key, Func<double?> fallback, bool strict = false)
    {
        var value = Get(key, new Func<object?>(() => fallback()));
        return DataNumber.Float(Scalar(value), null, strict) ?? fallback();
    }
    public bool? Boolean(string? key = null, bool? fallback = false, bool strict = false)
    {
        var value = Scalar(Get(key, fallback));
        return strict && Arr.IsEmptyField(value) ? fallback : DataBoolean.Read(value) ?? (strict ? fallback : false);
    }
    public double Clamp(string key, double min, double max, double fallback = 0) => PhpNumber.ClampValue(Scalar(Get(key)), min, max, fallback);
    public Guid? Uuid(string key) => DataIdentifiers.ReadUuid(Scalar(Get(key)), key);
    public CalendarInterval? Interval(string key, object? unit = null)
    {
        if (IsNotFilled(key)) return null;
        var value = Scalar(Get(key));
        if (unit is null) return GetUtf8(key) is byte[] bytes ? CalendarInterval.Make(bytes.AsSpan()) : value is string text ? CalendarInterval.Make(text) : null;
        return CalendarInterval.FromNumber(DataNumber.Float(value, 0, false) ?? 0, CalendarInterval.ReadUnit(unit));
    }
    public DateTimeOffset? Date(string key, string? format = null, object? timezone = null)
    {
        if (IsNotFilled(key)) return null;
        var value = Get(key);
        return value is byte[] bytes ? Support.Date.Parse(bytes.AsSpan(), format, timezone) : Support.Date.Parse(DataString.Read(value, false), format, timezone);
    }
    public Ulid? Ulid(string key) => DataIdentifiers.ReadUlid(Scalar(Get(key)), key);
    public T? Enum<T>(string key, T? fallback = null) where T : struct, Enum
    {
        return Enum(key, typeof(T), fallback) is T parsed ? parsed : null;
    }
    public T? Enum<T>(string key, Func<T?> fallback) where T : struct, Enum => Enum<T>(key) ?? fallback();
    public object? Enum(string key, Type enumType, object? fallback = null)
    {
        ArgumentNullException.ThrowIfNull(enumType);
        var value = Scalar(Get(key));
        return (Arr.IsEmptyField(value) || !enumType.IsEnum ? null : DataEnums.Read(enumType, value)) ?? (fallback is Func<object?> factory ? factory() : fallback);
    }
    public Dictionary<string, T> Enums<T>(string key) where T : struct, Enum
    {
        return Enums(key, typeof(T)).ToDictionary(entry => entry.Key, entry => (T)(object)entry.Value, StringComparer.Ordinal);
    }
    public Dictionary<string, Enum> Enums(string key, Type enumType)
    {
        ArgumentNullException.ThrowIfNull(enumType);
        var result = new Dictionary<string, Enum>(StringComparer.Ordinal);
        if (!enumType.IsEnum || IsNotFilled(key)) return result;
        foreach (var (name, item) in Array(key)) if (DataEnums.Read(enumType, Scalar(item)) is { } parsed) result[name] = parsed;
        return result;
    }
    public object? WhenEnum<T>(string key, Func<T, object?> callback, Func<object?>? fallback = null) where T : struct, Enum
    {
        if (Enum<T>(key) is not { } parsed) return fallback is null ? this : fallback();
        var result = callback(parsed);
        return Arr.Truthy(result) ? result : this;
    }
    public object? WhenEnum(string key, Type enumType, Func<Enum, object?> callback, Func<object?>? fallback = null)
    {
        if (Enum(key, enumType) is not Enum parsed) return fallback is null ? this : fallback();
        var result = callback(parsed);
        return Arr.Truthy(result) ? result : this;
    }
    public bool? BooleanOrElse(string key, Func<bool?> fallback, bool strict = false)
    {
        var missing = new object(); var value = Get(key, missing);
        if (ReferenceEquals(value, missing)) return strict ? fallback() : fallback() == true;
        if (strict && Arr.IsEmptyField(Scalar(value))) return fallback();
        return DataBoolean.Read(Scalar(value)) ?? (strict ? fallback() : false);
    }
    public Dictionary<string, object?> Only(params string[] keys)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        var missing = new object();
        foreach (var key in keys)
        {
            var value = Get(key, missing);
            if (!ReferenceEquals(value, missing)) Arr.SetPath(result, key, value);
        }
        return result;
    }
    public Dictionary<string, object?> Except(params string[] keys) => Arr.Except(ToArray(), keys);
    public Dictionary<string, object?> Array() => ToArray();
    public Dictionary<string, object?> Array(string key) => Get(key) is byte[] bytes ? new(StringComparer.Ordinal) { ["0"] = bytes } : Arr.Wrap(Get(key));
    public Dictionary<string, object?> Array(string[] keys) => Only(keys);
    public Collection Collect() => new(ToArray());
    public Collection Collect(string key) => new(Array(key));
    public Collection Collect(string[] keys) => new(Only(keys));
    object IArrayable.ToArrayValue() => ToArray();
}
