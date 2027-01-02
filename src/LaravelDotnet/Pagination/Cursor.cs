using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Pagination;

public sealed class Cursor : IArrayable
{
    private readonly Dictionary<string, object?> parameters;
    private readonly object? direction;

    public Cursor(IReadOnlyDictionary<string, object?> parameters, bool pointsToNextItems = true)
        : this(parameters, (object)pointsToNextItems) { }

    private Cursor(IReadOnlyDictionary<string, object?> parameters, object? direction)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        this.parameters = Arr.CopyMap(parameters); this.direction = Arr.Copy(direction);
    }

    public bool PointsToNextItems => Arr.Truthy(direction);
    public bool PointsToPreviousItems => !PointsToNextItems;

    public object? Parameter(string name) => parameters.TryGetValue(name, out var value)
        ? Arr.Copy(value) : throw new KeyNotFoundException($"Unable to find parameter [{name}] in pagination item.");

    public IReadOnlyList<object?> Parameters(IEnumerable<string> names) => names.Select(Parameter).ToArray();
    internal bool TryGetParameter(string name, out object? value)
    {
        if (parameters.TryGetValue(name, out var stored)) { value = Arr.Copy(stored); return true; }
        value = null; return false;
    }

    public IReadOnlyDictionary<string, object?> ToDictionary()
    {
        var result = new Dictionary<string, object?>(); var nextIndex = 0;
        foreach (var pair in parameters) result[Arr.ReindexNumericKey(pair.Key, ref nextIndex)] = Arr.Copy(pair.Value);
        result["_pointsToNextItems"] = Arr.Copy(direction);
        return result;
    }

    object IArrayable.ToArrayValue() => ToDictionary();
    public string Encode() => Convert.ToBase64String(Encoding.UTF8.GetBytes(PhpJsonEncoding.Serialize(ToDictionary())))
        .Replace('+', '-').Replace('/', '_').TrimEnd('=');

    public static Cursor? FromEncoded(string? encoded)
    {
        if (encoded is null) return null;
        try
        {
            // PHP's default base64_decode ignores non-alphabet bytes, including padding.
            var alphabet = new StringBuilder();
            foreach (var value in encoded)
            {
                var character = value switch { '-' => '+', '_' => '/', _ => value };
                if (character is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '+' or '/') alphabet.Append(character);
            }
            if (alphabet.Length % 4 == 1) alphabet.Length--;
            var base64 = alphabet.ToString(); base64 = base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=');
            using var document = JsonDocument.Parse(Convert.FromBase64String(base64));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("_pointsToNextItems", out var flag)) return null;
            var values = (Dictionary<string, object?>)JsonData.ConvertJson(root)!; values.Remove("_pointsToNextItems");
            return new(values, JsonData.ConvertJson(flag));
        }
        catch (FormatException) { return null; }
        catch (JsonException) { return null; }
    }
    public static Cursor? FromEncoded(Microsoft.Extensions.Primitives.StringValues encoded)
        => encoded.Count == 1 ? FromEncoded(encoded[0]) : null;
    public static Cursor? FromEncoded(object? encoded) => encoded switch
    {
        string text => FromEncoded(text), Microsoft.Extensions.Primitives.StringValues values => FromEncoded(values), _ => null,
    };
}
