using System.Text.Json.Serialization;

namespace LaravelDotnet.Database.Eloquent;

public sealed record PivotRecord(object? Id, IReadOnlyDictionary<string, object?>? Attributes = null);

public sealed record PivotChanges(
    [property: JsonPropertyName("attached")] IReadOnlyList<object?> Attached,
    [property: JsonPropertyName("detached")] IReadOnlyList<object?> Detached,
    [property: JsonPropertyName("updated")] IReadOnlyList<object?> Updated);

public sealed record PivotToggleChanges(
    [property: JsonPropertyName("attached")] IReadOnlyList<object?> Attached,
    [property: JsonPropertyName("detached")] IReadOnlyList<object?> Detached);
