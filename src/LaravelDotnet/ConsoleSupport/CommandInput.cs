using System.Collections;
using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>Detached command arguments and options with Laravel's shared data-access contract.</summary>
public sealed class CommandInput : IReadOnlyCollection<KeyValuePair<string, object?>>, IArrayable, IJsonable
{
    private Fluent arguments;
    private Fluent options;
    private Fluent data;
    private Fluent boundArguments;
    private Fluent boundOptions;
    internal CommandSignatureDefinition? BoundDefinition { get; set; }
    internal IReadOnlySet<string>? SuppliedArguments { get; set; }
    internal IReadOnlySet<string>? SuppliedOptions { get; set; }
    internal IReadOnlyList<string> UnparsedTokens { get; set; } = [];
    public bool IsInteractive { get; set; } = true;
    internal void ReplaceValues(CommandInput values)
    {
        arguments = values.arguments; options = values.options; data = values.data;
        boundArguments = values.boundArguments; boundOptions = values.boundOptions;
        BoundDefinition = values.BoundDefinition; SuppliedArguments = values.SuppliedArguments;
        SuppliedOptions = values.SuppliedOptions; UnparsedTokens = values.UnparsedTokens;
    }

    public CommandInput(IEnumerable<KeyValuePair<string, object?>>? arguments = null, IEnumerable<KeyValuePair<string, object?>>? options = null)
    {
        this.arguments = new Fluent(arguments ?? []);
        this.options = new Fluent(options ?? []);
        boundArguments = this.arguments; boundOptions = this.options;
        data = new Fluent(Arr.Collapse(new object[] { this.options.ToDictionary(), this.arguments.ToDictionary() }));
    }

    internal CommandInput(IEnumerable<KeyValuePair<string, object?>> arguments, IEnumerable<KeyValuePair<string, object?>> options,
        IEnumerable<KeyValuePair<string, object?>> boundArguments, IEnumerable<KeyValuePair<string, object?>> boundOptions) : this(arguments, options)
    { this.boundArguments = new Fluent(boundArguments); this.boundOptions = new Fluent(boundOptions); }

    internal bool TryArgument(string key, out object? value) => TryValue(boundArguments, key, out value);
    internal bool TryOption(string key, out object? value) => TryValue(boundOptions, key, out value);
    private static bool TryValue(Fluent values, string key, out object? value)
    {
        var missing = new object(); value = values.Value(key, missing);
        if (!ReferenceEquals(value, missing)) return true;
        value = null; return false;
    }

    public int Count => data.Count;
    public bool IsEmpty => data.IsEmpty;
    public object? this[string key] => Input(key);
    public object? Input(string? key = null, object? fallback = null) => data.Get(key, fallback);
    public Dictionary<string, object?> Arguments() => arguments.ToDictionary();
    public Dictionary<string, object?> Options() => options.ToDictionary();
    public Dictionary<string, object?> All(params string[] keys)
    {
        if (keys.Length == 0) return data.ToDictionary();
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var key in keys) Arr.SetPath(result, key, data.Get(key));
        return result;
    }
    public Dictionary<string, object?> Only(params string[] keys) => data.Only(keys);
    public Dictionary<string, object?> Except(params string[] keys) => data.Except(keys);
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

    public Stringable String(string key, string? fallback = null, bool strict = false) => new(data.String(key, fallback, strict));
    public Stringable Str(string key, string? fallback = null, bool strict = false) => String(key, fallback, strict);
    public bool? Boolean(string key, bool? fallback = false, bool strict = false) => data.Boolean(key, fallback, strict);
    public long? Integer(string key, long? fallback = 0, bool strict = false) => data.Integer(key, fallback, strict);
    public double? Float(string key, double? fallback = 0, bool strict = false) => data.Float(key, fallback, strict);
    public double Clamp(string key, double min, double max, double fallback = 0) => data.Clamp(key, min, max, fallback);
    public DateTimeOffset? Date(string key, string? format = null, object? timezone = null) => data.Date(key, format, timezone);
    public CalendarInterval? Interval(string key, object? unit = null) => data.Interval(key, unit);
    public Guid? Uuid(string key) => data.Uuid(key);
    public Ulid? Ulid(string key) => data.Ulid(key);

    public Stringable StringOrElse(string key, Func<string?> fallback, bool strict = false) => new(data.StringOrElse(key, fallback, strict));
    public bool? BooleanOrElse(string key, Func<bool?> fallback, bool strict = false) => data.BooleanOrElse(key, fallback, strict);
    public long? IntegerOrElse(string key, Func<long?> fallback, bool strict = false) => data.IntegerOrElse(key, fallback, strict);
    public double? FloatOrElse(string key, Func<double?> fallback, bool strict = false) => data.FloatOrElse(key, fallback, strict);

    public T? Enum<T>(string key, T? fallback = null) where T : struct, Enum => data.Enum(key, fallback);
    public object? Enum(string key, Type enumType, object? fallback = null) => data.Enum(key, enumType, fallback);
    public Dictionary<string, Enum> Enums(string key, Type enumType) => data.Enums(key, enumType);
    public object? WhenEnum(string key, Type enumType, Func<Enum, object?> callback, Func<object?>? fallback = null) =>
        CallbackResult(data.WhenEnum(key, enumType, callback, fallback));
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

    public Dictionary<string, object?> ToDictionary() => All();
    object IArrayable.ToArrayValue() => All();
    public string ToJson(JsonSerializerOptions? options = null) => data.ToJson(options);
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => data.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
