using System.Collections;
using System.Reflection;
using System.Text.Json;

namespace LaravelDotnet.Support;

public sealed class Fluent : IReadOnlyCollection<KeyValuePair<string, object?>>, IArrayable, IJsonable
{
    private readonly Dictionary<string, object?> attributes = new(StringComparer.Ordinal);

    public Fluent() { }

    public Fluent(IEnumerable<KeyValuePair<string, object?>> attributes) => Fill(attributes);

    public Fluent(object attributes) => Fill(ObjectAttributes(attributes));

    private static IEnumerable<KeyValuePair<string, object?>> ObjectAttributes(object source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source is IEnumerable<KeyValuePair<string, object?>> pairs) return pairs;
        if (Arr.Accessible(source)) return Arr.Entries(source);
        if (source is string || source.GetType().IsPrimitive || source is decimal || source.GetType().IsEnum)
            throw new ArgumentException("Fluent attributes require a collection or an object with public members.", nameof(source));
        if (source is IEnumerable sequence)
            return sequence.Cast<object?>().Select((value, index) =>
                KeyValuePair.Create(index.ToString(System.Globalization.CultureInfo.InvariantCulture), value));

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public;
        var type = source.GetType();
        var properties = type.GetProperties(flags)
            .Where(property => property.GetMethod?.IsPublic == true && property.GetIndexParameters().Length == 0)
            .Select(property => KeyValuePair.Create(property.Name, property.GetValue(source)));
        return properties.Concat(type.GetFields(flags).Select(field => KeyValuePair.Create(field.Name, field.GetValue(source))));
    }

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

    public Dictionary<string, object?> Array() => ToDictionary();

    public Collection Collect() => new(attributes);
    public Collection Collect(string path) => new(Get(path));
    public Collection Collect(string[] paths) => new(Only(paths));

    public Dictionary<string, object?> Array(string path) =>
        Get(path) switch { byte[] bytes => new(StringComparer.Ordinal) { ["0"] = bytes }, IArrayable nested => Arr.Wrap(nested.ToArrayValue()), var value => Arr.Wrap(value) };

    public Dictionary<string, object?> Array(string[] paths) => Only(paths);

    public Guid? Uuid(string path) => DataIdentifiers.ReadUuid(Get(path), path);
    public DateTimeOffset? Date(string path, string? format = null, object? timezone = null) => DataTemporal.Date(Get(path), format, timezone);
    public CalendarInterval? Interval(string path, object? unit = null) => DataTemporal.Interval(Get(path), unit);

    public long? Integer(string path, long? fallback = 0, bool strict = false) =>
        DataNumber.Integer(Get(path, fallback), fallback, strict);

    public double? Float(string path, double? fallback = 0, bool strict = false) =>
        DataNumber.Float(Get(path, fallback), fallback, strict);

    public long? IntegerOrElse(string path, Func<long?> fallback, bool strict = false)
    {
        var missing = new object();
        var value = Get(path, missing);
        if (ReferenceEquals(value, missing)) return DataNumber.Integer(fallback(), null, strict);
        return DataNumber.Integer(value, null, strict) ?? fallback();
    }

    public double? FloatOrElse(string path, Func<double?> fallback, bool strict = false)
    {
        var missing = new object();
        var value = Get(path, missing);
        if (ReferenceEquals(value, missing)) return DataNumber.Float(fallback(), null, strict);
        return DataNumber.Float(value, null, strict) ?? fallback();
    }

    public string String(string path, string? fallback = null, bool strict = false) =>
        DataString.Read(Get(path, fallback), strict) ?? fallback ?? "";

    public string Str(string path, string? fallback = null, bool strict = false) => String(path, fallback, strict);

    public string StringOrElse(string path, Func<string?> fallback, bool strict = false)
    {
        var missing = new object();
        var value = Get(path, missing);
        return (ReferenceEquals(value, missing) ? null : DataString.Read(value, strict)) ?? fallback() ?? "";
    }

    public bool? Boolean(string path, bool? fallback = false, bool strict = false)
    {
        var value = Get(path, fallback);
        if (strict && Arr.IsEmptyField(value)) return fallback;
        return DataBoolean.Read(value) ?? (strict ? fallback : false);
    }

    public bool? BooleanOrElse(string path, Func<bool?> fallback, bool strict = false)
    {
        var missing = new object();
        var value = Get(path, missing);
        if (ReferenceEquals(value, missing)) return strict ? fallback() : fallback() == true;
        if (strict && Arr.IsEmptyField(value)) return fallback();
        return DataBoolean.Read(value) ?? (strict ? fallback() : false);
    }

    public double Clamp(string path, double min, double max, double fallback = 0) =>
        PhpNumber.ClampValue(Get(path), min, max, fallback);

    public Ulid? Ulid(string path) => DataIdentifiers.ReadUlid(Get(path), path);

    public T? Enum<T>(string path, T? fallback = null) where T : struct, Enum =>
        Enum(path, typeof(T), fallback) is T parsed ? parsed : null;

    public T? Enum<T>(string path, Func<T?> fallback) where T : struct, Enum => Enum<T>(path) ?? fallback();

    public object? Enum(string path, Type enumType, object? fallback = null)
    {
        ArgumentNullException.ThrowIfNull(enumType);
        var value = EnumScalar(Get(path));
        return (Arr.IsEmptyField(value) || !enumType.IsEnum ? null : DataEnums.Read(enumType, value)) ?? (fallback is Func<object?> factory ? factory() : fallback);
    }

    public Dictionary<string, T> Enums<T>(string path) where T : struct, Enum =>
        Enums(path, typeof(T)).ToDictionary(entry => entry.Key, entry => (T)(object)entry.Value, StringComparer.Ordinal);

    public Dictionary<string, Enum> Enums(string path, Type enumType)
    {
        ArgumentNullException.ThrowIfNull(enumType);
        var result = new Dictionary<string, Enum>(StringComparer.Ordinal);
        if (!enumType.IsEnum || Arr.IsEmptyField(EnumScalar(Get(path)))) return result;
        foreach (var (key, item) in Array(path))
            if (DataEnums.Read(enumType, EnumScalar(item)) is { } parsed) result[key] = parsed;
        return result;
    }

    private static object? EnumScalar(object? value) => value is byte[] bytes ? System.Text.Encoding.Latin1.GetString(bytes) : value;

    public object? WhenEnum<T>(string path, Func<T, object?> callback, Func<object?>? fallback = null) where T : struct, Enum
    {
        if (Enum<T>(path) is not { } parsed) return fallback is null ? this : fallback();
        var result = callback(parsed);
        return Arr.Truthy(result) ? result : this;
    }

    public object? WhenEnum(string path, Type enumType, Func<Enum, object?> callback, Func<object?>? fallback = null)
    {
        if (Enum(path, enumType) is not Enum parsed) return fallback is null ? this : fallback();
        var result = callback(parsed);
        return Arr.Truthy(result) ? result : this;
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

    public Dictionary<string, object?> Except(params string[] keys) => Arr.Except(attributes, keys);

    public Fluent Set(string path, object? value)
    {
        Arr.SetPath(attributes, path, Arr.Copy(value), expandWildcards: true);
        return this;
    }

    public bool Has(params string[] keys) => keys.Length == 0 || Arr.Has(attributes, keys);
    public bool Exists(params string[] keys) => Has(keys);
    public bool Missing(params string[] keys) => !Has(keys);
    public bool HasAny(params string[] keys) => Arr.HasAny(attributes, keys);
    public bool Filled(params string[] keys) => keys.All(key => !EmptyField(key));
    public bool IsNotFilled(params string[] keys) => keys.All(EmptyField);
    public bool AnyFilled(params string[] keys) => keys.Any(key => !EmptyField(key));

    private bool EmptyField(string key) => Arr.IsEmptyField(Arr.ReadRowPath(attributes, key.Split('.'), 0));

    public object? WhenHas(string key, Func<object?, object?> callback, Func<object?>? fallback = null) =>
        When(Has(key), key, callback, fallback);

    public object? WhenFilled(string key, Func<object?, object?> callback, Func<object?>? fallback = null) =>
        When(Filled(key), key, callback, fallback);

    public object? WhenMissing(string key, Func<object?, object?> callback, Func<object?>? fallback = null) =>
        When(Missing(key), key, callback, fallback);

    private object? When(bool matches, string key, Func<object?, object?> callback, Func<object?>? fallback)
    {
        if (!matches) return fallback is null ? this : fallback();
        var result = callback(Get(key));
        return Arr.Truthy(result) ? result : this;
    }

    public Fluent Fill(IEnumerable<KeyValuePair<string, object?>> values)
    {
        var updates = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in values) updates[key] = Arr.Copy(value);
        foreach (var update in updates) attributes[update.Key] = update.Value;
        return this;
    }

    public bool Remove(string key) => attributes.Remove(key);
    public Dictionary<string, object?> ToDictionary() => Arr.CopyMap(attributes);
    object IArrayable.ToArrayValue() => ToDictionary();

    public string ToJson(JsonSerializerOptions? options = null) => SerializeValue(attributes, options);

    internal static string SerializeValue(object? value, JsonSerializerOptions? options) =>
        JsonSerializer.Serialize(JsonValue(value, 0, options is { MaxDepth: > 0 } ? options.MaxDepth : 64), options);

    public string ToPrettyJson(JsonSerializerOptions? options = null) => ToJson(PrettyOptions(options));

    internal static JsonSerializerOptions PrettyOptions(JsonSerializerOptions? options)
    {
        var pretty = options is null ? new JsonSerializerOptions() : new JsonSerializerOptions(options);
        pretty.WriteIndented = true;
        pretty.IndentSize = 4;
        return pretty;
    }

    private static object? JsonValue(object? value, int depth, int maxDepth)
    {
        if (value is IJsonSerializable serializable)
        {
            if (depth >= maxDepth) throw new JsonException("Collection exceeds the allowed JSON depth.");
            value = serializable.JsonSerialize();
        }
        if (value is Fluent fluent) value = fluent.attributes;
        else if (value is IJsonable jsonable) value = JsonData.Decode(jsonable.ToJson());
        else if (value is IArrayable item)
        {
            if (depth >= maxDepth) throw new JsonException("Array representation exceeds the allowed JSON depth.");
            return JsonValue(item.ToArrayValue(), depth + 1, maxDepth);
        }
        if (!Arr.Accessible(value)) return value;
        if (depth >= maxDepth) throw new JsonException("Fluent attributes exceed the allowed JSON depth.");
        var entries = Arr.Entries(value!);
        object? ConvertValue(KeyValuePair<string, object?> entry) => JsonValue(entry.Value, depth + 1, maxDepth);
        return Arr.IsList(value!) ? entries.Select(ConvertValue).ToArray() :
            entries.ToDictionary(entry => entry.Key, ConvertValue, StringComparer.Ordinal);
    }

    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => ToDictionary().GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
