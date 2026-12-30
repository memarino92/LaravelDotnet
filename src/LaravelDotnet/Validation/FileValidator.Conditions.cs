using System.Globalization;
using System.Text.Json;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Validation;

internal sealed partial class FilePolicy
{
    private static bool IsValuePresence(string name) => name is "required_if" or "required_unless" or "present_if" or "present_unless"
        or "missing_if" or "missing_unless" or "prohibited_if" or "prohibited_unless";
    private static string NativeRuleName(string name) => JsonValidator.NormalizeRuleName(name) switch
    {
        "bool" => "boolean",
        "requiredif" => "required_if", "requiredunless" => "required_unless",
        "presentif" => "present_if", "presentunless" => "present_unless",
        "missingif" => "missing_if", "missingunless" => "missing_unless",
        "prohibitedif" => "prohibited_if", "prohibitedunless" => "prohibited_unless",
        "requiredwith" => "required_with", "requiredwithall" => "required_with_all",
        "requiredwithout" => "required_without", "requiredwithoutall" => "required_without_all",
        "presentwith" => "present_with", "presentwithall" => "present_with_all",
        "missingwith" => "missing_with", "missingwithall" => "missing_with_all", _ => name
    };
    private static object? NativePlain(object? value) => value is JsonElement json ? JsonData.ConvertJson(json) : value;
    private static bool NativeBoolean(object? value, string[] parameters)
    {
        value = NativePlain(value);
        if (value is bool) return true;
        if (parameters.FirstOrDefault() == "strict") return false;
        return value is string text ? text is "0" or "1" : Arr.Integral(value) && Convert.ToDecimal(value, CultureInfo.InvariantCulture) is 0 or 1;
    }
    private static bool NativeArray(object? value, string[] parameters)
    {
        value = NativePlain(value);
        if (!Arr.Accessible(value)) return false;
        return parameters.Length == 0 || Arr.Entries(value!).All(entry => parameters.Contains(entry.Key, StringComparer.Ordinal));
    }
    private static string? ValuePresenceError(string name, string[] parameters, JsonFieldValidationContext context, bool missing, object? value)
    {
        if (parameters.Length < 2) throw new ArgumentException($"Validation rule {name} requires at least 2 parameters.");
        var reference = parameters[0];
        if (name == "required_if" && !context.HasNativeValue(reference)) return null;
        var other = NativePlain(context.GetNativeValue(reference));
        var boolean = other is bool || context.NativeHasBooleanRule(reference);
        var matches = parameters.Skip(1).Any(parameter =>
        {
            object? candidate = boolean && parameter is "true" or "false" ? parameter == "true" : parameter;
            if (other is null && candidate is string text && text.Equals("null", StringComparison.OrdinalIgnoreCase)) candidate = null;
            if (other is IFormFile && candidate is not bool) return false;
            return Arr.ValuesEqual(other, candidate, strict: other is null or bool);
        });
        var unless = name.EndsWith("_unless", StringComparison.Ordinal);
        if (matches == unless) return null;
        return name switch
        {
            "required_if" when IsEmptyNative(value) => "The :attribute field is required when :other is :value.",
            "required_unless" when IsEmptyNative(value) => "The :attribute field is required unless :other is in :values.",
            "present_if" when missing => "The :attribute field must be present when :other is :value.",
            "present_unless" when missing => "The :attribute field must be present unless :other is :value.",
            "missing_if" when !missing => "The :attribute field must be missing when :other is :value.",
            "missing_unless" when !missing => "The :attribute field must be missing unless :other is :value.",
            "prohibited_if" when !IsEmptyNative(value) => "The :attribute field is prohibited when :other is :value.",
            "prohibited_unless" when !IsEmptyNative(value) => "The :attribute field is prohibited unless :other is in :values.",
            _ => null
        };
    }
}
