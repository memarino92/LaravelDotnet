using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private sealed class FileProjectionConverter : JsonConverter<IFormFile>
    {
        public override bool CanConvert(Type typeToConvert) => typeof(IFormFile).IsAssignableFrom(typeToConvert);
        public override IFormFile Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => throw new NotSupportedException();
        public override void Write(Utf8JsonWriter writer, IFormFile value, JsonSerializerOptions options) => writer.WriteNullValue();
    }
    private static readonly JsonSerializerOptions FileProjectionOptions = new() { Converters = { new FileProjectionConverter() } };

    // The projection supplies container paths only. File policies receive original native values; streams are never serialized.
    internal MessageBag ValidateFiles(IReadOnlyDictionary<string, object?> input)
    {
        var projection = JsonSerializer.SerializeToElement(input, FileProjectionOptions);
        return RunValidation(projection, nativeInput: input).Errors;
    }
    private static object? ReadNativeValue(object? root, string[] path)
    {
        if (root is null) return null;
        object? current = root;
        foreach (var key in path)
        {
            if (current is JsonElement json)
            {
                if (json.ValueKind == JsonValueKind.Object && json.TryGetProperty(key, out var property)) current = property;
                else if (json.ValueKind == JsonValueKind.Array && Arr.TryNumericKey(key, out var index) && index >= 0 && index < json.GetArrayLength()) current = json[(int)index];
                else return null;
            }
            else if (!Arr.TryKey(current, key, out current)) return null;
        }
        return current;
    }
    internal static object? ReadNativeAttribute(object? input, string attribute) =>
        ReadNativeValue(input, ParsePath(attribute).Select(segment => segment.Name).ToArray());
    private static string FormatNativeFailure(string name, string fallback, string?[] parameters, object? nativeValue,
        Field source, string[] path, JsonElement value, ValidationRun run)
    {
        var kind = name switch { "required" => Rule.Required, "present" => Rule.Present, "filled" => Rule.Filled, "missing" => Rule.Missing, "prohibited" => Rule.Prohibited, "extensions" => Rule.Extensions, "mimes" => Rule.Mimes, "mimetypes" => Rule.Mimetypes, "image" => Rule.Image, "dimensions" => Rule.Dimensions, "encoding" => Rule.Encoding, "min" or "max" or "size" or "between" => Rule.SizeCheck, _ => Rule.File };
        var limit = kind == Rule.SizeCheck ? SizeLimit.Parse(name, string.Join(',', parameters)) : null;
        if (limit is not null) limit = limit with { LowerText = parameters[0]!, UpperText = parameters[^1]! };
        var check = new Check(kind, Size: limit,
            Name: name, MessageParameters: parameters);
        var field = nativeValue is IFormFile ? new Field(source.Path, [new Check(Rule.File)], false) : source;
        return run.Messages.Format(check, field, path, value, run, fallback, expandFallback: true);
    }
    internal static string[] ParseFileParameters(string text) => ParseChoiceFields(text).Select(value => value ?? "").ToArray();
    internal static string?[] ParseNativeCustomParameters(string text) => ParseChoiceFields(text);
    internal static decimal NativeFileMeasure(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Array => value.GetArrayLength(),
        JsonValueKind.Object => value.EnumerateObject().Count(),
        _ => (TextOrNumber(value) ?? (value.ValueKind == JsonValueKind.True ? "1" : "")).EnumerateRunes().Count()
    };
}
