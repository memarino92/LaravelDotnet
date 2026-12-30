using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    /// <summary>Validates and returns a detached container with typed access and field-selection helpers.</summary>
    public ValidatedInput Safe(JsonElement input, bool excludeUnvalidatedArrayKeys = false) =>
        new(Validated(input, excludeUnvalidatedArrayKeys));

    public ValidatedInput Safe(JsonElement input, IPresenceVerifier verifier, bool excludeUnvalidatedArrayKeys = false) =>
        new(Validated(input, verifier, excludeUnvalidatedArrayKeys));

    /// <summary>Validates and selects only the named validated fields.</summary>
    public Dictionary<string, object?> Safe(JsonElement input, string[] keys, bool excludeUnvalidatedArrayKeys = false) =>
        Safe(input, excludeUnvalidatedArrayKeys).Only(keys);

    public Dictionary<string, object?> Safe(JsonElement input, string[] keys, IPresenceVerifier verifier, bool excludeUnvalidatedArrayKeys = false) =>
        Safe(input, verifier, excludeUnvalidatedArrayKeys).Only(keys);

    /// <summary>Validates once, throws on errors, and returns only values addressed by the rules.</summary>
    /// <param name="input">The JSON object or array to validate.</param>
    /// <param name="excludeUnvalidatedArrayKeys">Restrict array/list parents with child rules to those child values.</param>
    public Dictionary<string, object?> Validated(JsonElement input, bool excludeUnvalidatedArrayKeys = false)
        => ExtractValidated(RunValidation(input), excludeUnvalidatedArrayKeys);

    public Dictionary<string, object?> Validated(JsonElement input, IPresenceVerifier verifier, bool excludeUnvalidatedArrayKeys = false)
    {
        ArgumentNullException.ThrowIfNull(verifier);
        return ExtractValidated(RunValidation(input, verifier), excludeUnvalidatedArrayKeys);
    }

    private static Dictionary<string, object?> ExtractValidated(ValidationRun run, bool excludeUnvalidatedArrayKeys)
    {
        if (run.Errors.Count > 0) throw new ValidationException(run.Errors);
        var parents = new HashSet<string>(StringComparer.Ordinal);
        if (excludeUnvalidatedArrayKeys)
            foreach (var resolved in run.Resolved.Where(resolved => !run.IsExcluded(resolved.Path)))
                for (var length = 1; length < resolved.Path.Length; length++)
                    parents.Add(JsonSerializer.Serialize(resolved.Path[..length]));

        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var resolved in run.Resolved)
        {
            if (run.IsExcluded(resolved.Path)) continue;
            var value = ReadPath(run.Root, resolved.Path);
            if (value.ValueKind == JsonValueKind.Undefined) continue;
            if (excludeUnvalidatedArrayKeys && value.ValueKind != JsonValueKind.Null &&
                resolved.Field.Rules.Any(check => check.Kind == Rule.List || check.Kind == Rule.Array && check.Keys is null) &&
                parents.Contains(JsonSerializer.Serialize(resolved.Path))) continue;
            SetValidatedValue(result, resolved.Path, JsonData.ConvertJson(value));
        }
        return result;
    }

    private static void SetValidatedValue(Dictionary<string, object?> target, string[] path, object? value)
    {
        for (var index = 0; index < path.Length - 1; index++)
        {
            var key = path[index];
            target.TryGetValue(key, out var current);
            var child = current as Dictionary<string, object?> ?? Arr.Wrap(Arr.Accessible(current) ? current : null);
            target[key] = child;
            target = child;
        }
        target[path[^1]] = value;
    }
}
