using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LaravelDotnet.Queue;

public sealed class InvalidPayloadException(string message, IReadOnlyDictionary<string, object?>? value = null, Exception? innerException = null)
    : ArgumentException(message, innerException)
{
    public IReadOnlyDictionary<string, object?>? Value { get; } = value;
}

internal static class QueueJson
{
    private static readonly JsonSerializerOptions PayloadOptions = CreateOptions();
    private static readonly JsonSerializerOptions FieldPayloadOptions = CreateOptions(new() { IncludeFields = true });
    private static JsonSerializerOptions CreateOptions(JsonSerializerOptions? source = null) { var options = source is null ? new JsonSerializerOptions() : new JsonSerializerOptions(source); ConfigureStrings(options); return options; }
    internal static string SerializeCommand(object value, JsonSerializerOptions? options = null) => JsonSerializer.Serialize(value, options is null ? PayloadOptions : CreateOptions(options));
    internal static void ConfigureStrings(JsonSerializerOptions options)
    {
        // Explicit application converters own their encoding contract.
        if (options.Converters.Any(converter => converter.CanConvert(typeof(string)))) return;
        var original = (JsonConverter<string>)options.GetConverter(typeof(string));
        options.Converters.Add(new StrictStringConverter(original));
    }
    internal static string Serialize(IReadOnlyDictionary<string, object?> payload, string queue, bool includeFields = false)
    {
        try { return JsonSerializer.Serialize(payload, includeFields ? FieldPayloadOptions : PayloadOptions); }
        catch (Exception error) when (error is EncoderFallbackException or JsonException) { throw Failure(payload, queue, error); }
    }
    internal static IQueueCommandSnapshot Capture(IQueueCommandSerializer serializer, object command, IReadOnlyDictionary<string, object?> payload, string queue)
    {
        try { return serializer.Capture(command); }
        catch (Exception error) when (error is EncoderFallbackException or JsonException) { throw Failure(payload, queue, error); }
    }
    private static InvalidPayloadException Failure(IReadOnlyDictionary<string, object?> payload, string queue, Exception error)
        => new($"Unable to JSON encode payload for job [{payload.GetValueOrDefault("displayName") ?? "unknown"}] on queue [{queue}]. {error.Message}", payload, error);
    private sealed class StrictStringConverter(JsonConverter<string> original) : JsonConverter<string>
    {
        private static readonly UTF8Encoding StrictUtf8 = new(false, true);
        public override bool HandleNull => original.HandleNull;
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => original.Read(ref reader, typeToConvert, options);
        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) { StrictUtf8.GetByteCount(value); original.Write(writer, value, options); }
        public override string ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => original.ReadAsPropertyName(ref reader, typeToConvert, options);
        public override void WriteAsPropertyName(Utf8JsonWriter writer, string value, JsonSerializerOptions options) { StrictUtf8.GetByteCount(value); original.WriteAsPropertyName(writer, value, options); }
    }
}
