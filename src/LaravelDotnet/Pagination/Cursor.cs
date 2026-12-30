using System.Text;
using System.Text.Json;

namespace LaravelDotnet.Pagination;

public sealed class Cursor
{
    private readonly Dictionary<string, object?> parameters;

    public Cursor(IReadOnlyDictionary<string, object?> parameters, bool pointsToNextItems = true)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        this.parameters = new(parameters);
        PointsToNextItems = pointsToNextItems;
    }

    public bool PointsToNextItems { get; }
    public bool PointsToPreviousItems => !PointsToNextItems;

    public object? Parameter(string name) => parameters.TryGetValue(name, out var value)
        ? value : throw new KeyNotFoundException($"Unable to find parameter [{name}] in pagination item.");

    public IReadOnlyList<object?> Parameters(IEnumerable<string> names) => names.Select(Parameter).ToArray();

    public IReadOnlyDictionary<string, object?> ToDictionary()
    {
        var result = new Dictionary<string, object?>(parameters);
        result["_pointsToNextItems"] = PointsToNextItems;
        return result;
    }

    public string Encode() => Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(ToDictionary())))
        .Replace('+', '-').Replace('/', '_').TrimEnd('=');

    public static Cursor? FromEncoded(string? encoded)
    {
        if (encoded is null) return null;
        try
        {
            var base64 = encoded.Replace('-', '+').Replace('_', '/');
            base64 = base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=');
            using var document = JsonDocument.Parse(Convert.FromBase64String(base64));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("_pointsToNextItems", out var direction) ||
                direction.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return null;
            var values = new Dictionary<string, object?>();
            foreach (var property in root.EnumerateObject())
            {
                if (property.Name == "_pointsToNextItems") continue;
                values[property.Name] = property.Value.ValueKind switch
                {
                    JsonValueKind.String => property.Value.GetString(),
                    JsonValueKind.Number when property.Value.TryGetInt64(out var integer) => integer,
                    JsonValueKind.Number => property.Value.GetDouble(),
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    JsonValueKind.Null => null,
                    _ => property.Value.Clone()
                };
            }
            return new(values, direction.GetBoolean());
        }
        catch (FormatException) { return null; }
        catch (JsonException) { return null; }
    }
}
