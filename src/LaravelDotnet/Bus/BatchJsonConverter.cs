using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Encryption;
using LaravelDotnet.Support;

namespace LaravelDotnet.Bus;

public sealed class BatchJsonConverter : JsonConverter<Batch>
{
    public override bool CanConvert(Type typeToConvert) => typeof(Batch).IsAssignableFrom(typeToConvert);
    public override Batch? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => throw new NotSupportedException("Batch JSON is an outbound representation. Read batches through their repository.");
    public override void Write(Utf8JsonWriter writer, Batch value, JsonSerializerOptions options) => JsonSerializer.Serialize(writer, BatchJsonProjection.Create(value, options.MaxDepth > 0 ? options.MaxDepth : 64), options);
}

internal static class BatchJsonProjection
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    internal static object Create(Batch value, int maxDepth = 64) => Convert(value, new HashSet<object>(ReferenceEqualityComparer.Instance), 0, maxDepth)!;
    private static object? Convert(object? value, HashSet<object> path, int depth, int maxDepth)
    {
        if (value is null) return null;
        if (value is string text) return ValidText(text);
        if (value is char character) return ValidText(character.ToString());
        if (value is bool || value.GetType().IsPrimitive && value is not (float or double)) return value;
        if (value is DateTimeOffset date) return date.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture);
        if (value is DateTime time) return new DateTimeOffset(time).ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture);
        if (value is byte[] raw) return Text(raw);
        if (value is Enum enumeration) return EnumNames.BackingValue(enumeration);
        if (value is double number && !double.IsFinite(number) || value is float single && !float.IsFinite(single)) throw new JsonException("Batch JSON cannot contain nonfinite numbers.");
        if (value.GetType().IsValueType) return value;
        if (value is Delegate named && named.GetInvocationList().Length == 1 && named.Target is NamedBatchCallback reference) return ValidText(reference.Name);
        if (value is Stream or WaitHandle or Thread or IServiceProvider or System.Runtime.InteropServices.SafeHandle) throw new JsonException("Batch JSON cannot contain runtime resources.");
        if (depth >= maxDepth) throw new JsonException("Batch exceeds the allowed JSON depth.");
        if (!path.Add(value!)) throw new JsonException("Batch JSON contains a recursive value.");
        try
        {
            if (value is Batch batch) return Convert(batch.Metadata(copyOptions: false), path, depth, maxDepth);
            if (value is Delegate) return new Dictionary<string, object?>();
            if (value is PhpReference alias) return Convert(alias.Value, path, depth, maxDepth);
            if (value is PhpObject envelope) return envelope.Properties.Where(pair => pair.Key switch { string key => !key.StartsWith('\0'), byte[] rawKey => rawKey.Length == 0 || rawKey[0] != 0, _ => true }).ToDictionary(pair => Key(pair.Key), pair => Convert(pair.Value, path, depth + 1, maxDepth), StringComparer.Ordinal);
            if (value is PhpValueArray array)
            {
                var entries = array.ToArray(); var list = entries.Select((pair, index) => pair.Key is long integer && integer == index).All(item => item);
                return list ? entries.Select(pair => Convert(pair.Value, path, depth + 1, maxDepth)).ToArray()
                    : entries.ToDictionary(pair => Key(pair.Key), pair => Convert(pair.Value, path, depth + 1, maxDepth), StringComparer.Ordinal);
            }
            if (value is IJsonSerializable serializable) return Convert(serializable.JsonSerialize(), path, depth, maxDepth);
            if (value is IJsonable jsonable) return Convert(JsonData.Decode(jsonable.ToJson()), path, depth, maxDepth);
            if (value is IArrayable arrayable) return Convert(arrayable.ToArrayValue(), path, depth, maxDepth);
            if (Arr.Accessible(value))
            {
                var entries = Arr.Entries(value!).ToArray();
                return Arr.IsList(value!) ? entries.Select(pair => Convert(pair.Value, path, depth + 1, maxDepth)).ToArray()
                    : entries.ToDictionary(pair => Key(pair.Key), pair => Convert(pair.Value, path, depth + 1, maxDepth), StringComparer.Ordinal);
            }
            return value;
        }
        finally { path.Remove(value!); }
    }
    private static string Key(object key) => key is byte[] raw ? Text(raw) : ValidText(System.Convert.ToString(key, CultureInfo.InvariantCulture)!);
    private static string ValidText(string text)
    {
        try { Utf8.GetByteCount(text); return text; } catch (EncoderFallbackException error) { throw new JsonException("Batch JSON requires valid Unicode strings and keys.", error); }
    }
    private static string Text(byte[] raw)
    {
        try { return Utf8.GetString(raw); } catch (DecoderFallbackException error) { throw new JsonException("Batch JSON requires valid UTF-8 strings and keys.", error); }
    }
}
