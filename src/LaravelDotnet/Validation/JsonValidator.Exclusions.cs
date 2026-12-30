using System.Globalization;
using System.Text.Json;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private static bool IsExclusion(Rule rule) => rule is Rule.Exclude or Rule.ExcludeIf or Rule.ExcludeUnless or Rule.ExcludeWith or Rule.ExcludeWithout;

    private static JsonElement ReadPath(JsonElement value, string[] path)
    {
        foreach (var key in path) value = Child(value, key);
        return value;
    }

    internal static JsonElement ReadAttribute(JsonElement input, string attribute) =>
        ReadPath(input, ParsePath(attribute).Select(segment => segment.Name).ToArray());

    private static bool ShouldExclude(Check check, Field field, string[] path, ValidationRun run)
    {
        if (check.Kind == Rule.Exclude) return true;
        if (check.Condition is { } condition)
        {
            var keys = ResolveOtherPath(condition.Other, field, path);
            var other = ReadPath(run.Root, keys);
            if (check.Kind == Rule.ExcludeIf && other.ValueKind == JsonValueKind.Undefined) return false;
            return ConditionMatches(condition, keys, other, run) == (check.Kind == Rule.ExcludeIf);
        }
        var references = check.Others!.Select(reference => ReadPath(run.Root, ResolveOtherPath(reference, field, path)));
        return check.Kind == Rule.ExcludeWith ? references.First().ValueKind != JsonValueKind.Undefined :
            references.Any(value => IsEmpty(value, IsBlank(value)));
    }

    private sealed class RemovalNode
    {
        public bool Remove { get; set; }
        public Dictionary<string, RemovalNode> Children { get; } = new(StringComparer.Ordinal);
    }

    private static JsonElement RemoveJsonPaths(JsonElement input, IEnumerable<string[]> paths)
    {
        var tree = new RemovalNode();
        foreach (var path in paths)
        {
            var node = tree;
            foreach (var key in path)
            {
                if (!node.Children.TryGetValue(key, out var child)) node.Children[key] = child = new RemovalNode();
                node = child;
            }
            node.Remove = true;
        }
        using var output = new MemoryStream();
        using (var writer = new Utf8JsonWriter(output)) WriteWithoutPaths(writer, input, tree);
        using var document = JsonDocument.Parse(output.ToArray());
        return document.RootElement.Clone();
    }

    private static void WriteWithoutPaths(Utf8JsonWriter writer, JsonElement value, RemovalNode node)
    {
        if (node.Children.Count == 0 || value.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object))
        {
            value.WriteTo(writer);
            return;
        }
        var entries = Entries(value).Where(pair => !node.Children.TryGetValue(pair.Key, out var child) || !child.Remove).ToArray();
        // PHP array deletion retains numeric keys; JSON objects represent a list with holes.
        var array = value.ValueKind == JsonValueKind.Array && (entries.Length == 0 ||
            entries.Select((entry, index) => entry.Key == index.ToString(CultureInfo.InvariantCulture)).All(match => match));
        if (array) writer.WriteStartArray(); else writer.WriteStartObject();
        foreach (var (key, item) in entries)
        {
            if (!array) writer.WritePropertyName(key);
            if (node.Children.TryGetValue(key, out var child)) WriteWithoutPaths(writer, item, child);
            else item.WriteTo(writer);
        }
        if (array) writer.WriteEndArray(); else writer.WriteEndObject();
    }
}
