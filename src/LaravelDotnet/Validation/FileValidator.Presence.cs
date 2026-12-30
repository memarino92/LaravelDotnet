using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

internal sealed partial class FilePolicy
{
    private static bool IsReferencePresence(string name) => name is "required_with" or "required_with_all" or "required_without" or "required_without_all"
        or "present_with" or "present_with_all" or "missing_with" or "missing_with_all" or "prohibits";
    private static bool IsImplicitPresence(string name) => name is "required" or "present" or "filled" or "missing" or "accepted" or "declined" || IsReferencePresence(name) && name != "prohibits"
        || IsValuePresence(name) && !name.StartsWith("prohibited_", StringComparison.Ordinal);
    private static bool IsEmptyNative(object? value)
    {
        if (value is JsonElement json)
        {
            if (json.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return true;
            if (json.ValueKind == JsonValueKind.String) value = json.GetString();
            else if (json.ValueKind == JsonValueKind.Array) return json.GetArrayLength() == 0;
            else if (json.ValueKind == JsonValueKind.Object) return !json.EnumerateObject().Any();
        }
        return value is null || value is string text && text.AsSpan().Trim(" \t\n\r\0\v").IsEmpty || Arr.Accessible(value) && !Arr.Entries(value!).Any();
    }
    private static string? ReferencePresenceError(string name, string[] references, JsonFieldValidationContext context, bool missing, object? value)
    {
        if (references.Length == 0 && name is "present_with" or "present_with_all" or "missing_with" or "missing_with_all")
            throw new ArgumentException($"Validation rule {name} requires at least 1 parameters.");
        var keyOnly = name is "present_with" or "present_with_all" or "missing_with" or "missing_with_all";
        var others = references.Select(reference => keyOnly ? context.HasNativeValue(reference) : !IsEmptyNative(context.GetNativeValue(reference)));
        return name switch
        {
            "required_with" when others.Any(present => present) && IsEmptyNative(value) => "The :attribute field is required when :values is present.",
            "required_with_all" when others.All(present => present) && IsEmptyNative(value) => "The :attribute field is required when :values are present.",
            "required_without" when others.Any(present => !present) && IsEmptyNative(value) => "The :attribute field is required when :values is not present.",
            "required_without_all" when others.All(present => !present) && IsEmptyNative(value) => "The :attribute field is required when none of :values are present.",
            "present_with" when others.Any(present => present) && missing => "The :attribute field must be present when :values is present.",
            "present_with_all" when others.All(present => present) && missing => "The :attribute field must be present when :values are present.",
            "missing_with" when others.Any(present => present) && !missing => "The :attribute field must be missing when :values is present.",
            "missing_with_all" when others.All(present => present) && !missing => "The :attribute field must be missing when :values are present.",
            "prohibits" when !IsEmptyNative(value) && others.Any(present => present) => "The :attribute field prohibits :other from being present.",
            _ => null
        };
    }
}
