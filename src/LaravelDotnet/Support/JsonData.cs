using System.Text.Json;

namespace LaravelDotnet.Support;

internal static class JsonData
{
    internal static object? Decode(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return ConvertJson(document.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static object? ConvertJson(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var map = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var property in value.EnumerateObject()) map[property.Name] = ConvertJson(property.Value);
            return map;
        }
        return value.ValueKind switch
        {
            JsonValueKind.Array => value.EnumerateArray().Select(ConvertJson).ToArray(),
            JsonValueKind.String => value.GetString(), JsonValueKind.True => true, JsonValueKind.False => false,
            JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
            JsonValueKind.Number => value.GetDouble(), _ => null
        };
    }
}
