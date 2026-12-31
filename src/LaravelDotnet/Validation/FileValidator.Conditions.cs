using System.Globalization;
using System.Text.Json;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Validation;

internal sealed partial class FilePolicy
{
    private static bool IsValuePresence(string name) => name is "required_if" or "required_unless" or "present_if" or "present_unless"
        or "missing_if" or "missing_unless" or "prohibited_if" or "prohibited_unless" or "accepted_if" or "declined_if" || IsConsentPresence(name);
    private static bool IsConsentPresence(string name) => name is "required_if_accepted" or "required_if_declined" or "prohibited_if_accepted" or "prohibited_if_declined";
    private static string NativeRuleName(string name) => JsonValidator.NormalizeRuleName(name) switch
    {
        "excludeif" => "exclude_if", "excludeunless" => "exclude_unless",
        "excludewith" => "exclude_with", "excludewithout" => "exclude_without",
        "bool" => "boolean", "int" => "integer",
        "dateformat" => "date_format", "dateequals" => "date_equals",
        "beforeorequal" => "before_or_equal", "afterorequal" => "after_or_equal",
        "startswith" => "starts_with", "endswith" => "ends_with",
        "doesntstartwith" => "doesnt_start_with", "doesntendwith" => "doesnt_end_with",
        "doesntcontain" => "doesnt_contain",
        "notregex" => "not_regex", "notin" => "not_in", "inarray" => "in_array",
        "multipleof" => "multiple_of", "activeurl" => "active_url",
        "alphanum" => "alpha_num", "alphadash" => "alpha_dash",
        "macaddress" => "mac_address", "hexcolor" => "hex_color",
        "arraykeys" => "array_keys", "requiredarraykeys" => "required_array_keys", "inarraykeys" => "in_array_keys",
        "digitsbetween" => "digits_between", "mindigits" => "min_digits", "maxdigits" => "max_digits",
        "acceptedif" => "accepted_if", "declinedif" => "declined_if",
        "requiredifaccepted" => "required_if_accepted", "requiredifdeclined" => "required_if_declined",
        "prohibitedifaccepted" => "prohibited_if_accepted", "prohibitedifdeclined" => "prohibited_if_declined",
        "requiredif" => "required_if", "requiredunless" => "required_unless",
        "presentif" => "present_if", "presentunless" => "present_unless",
        "missingif" => "missing_if", "missingunless" => "missing_unless",
        "prohibitedif" => "prohibited_if", "prohibitedunless" => "prohibited_unless",
        "requiredwith" => "required_with", "requiredwithall" => "required_with_all",
        "requiredwithout" => "required_without", "requiredwithoutall" => "required_without_all",
        "presentwith" => "present_with", "presentwithall" => "present_with_all",
        "missingwith" => "missing_with", "missingwithall" => "missing_with_all", _ => name
    };
    internal static object? NativePlain(object? value) => value is JsonElement json ? JsonData.ConvertJson(json) : value;
    private static bool IsDateComparison(string name) => name is "date_equals" or "before" or "before_or_equal" or "after" or "after_or_equal";
    private static bool IsSizeComparison(string name) => name is "gt" or "gte" or "lt" or "lte";
    private static bool IsDigitRule(string name) => name is "digits" or "digits_between" or "min_digits" or "max_digits";
    private static bool IsTextRule(string name) => name is "ascii" or "alpha" or "alpha_num" or "alpha_dash" or "lowercase" or "uppercase" or "base64";
    private static bool IsIdentifierRule(string name) => name is "ip" or "ipv4" or "ipv6" or "mac_address" or "hex_color" or "uuid" or "ulid" or "url";
    private static bool NativeAcceptance(object? value, bool accepted)
    {
        value = NativePlain(value);
        return value switch
        {
            bool boolean => boolean == accepted,
            string text => accepted ? text is "yes" or "on" or "1" or "true" : text is "no" or "off" or "0" or "false",
            _ => Arr.Integral(value) && Convert.ToDecimal(value, CultureInfo.InvariantCulture) == (accepted ? 1 : 0)
        };
    }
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
        return parameters.Length == 0 || Arr.Entries(value!).All(entry => JsonValidator.VisibleArrayKey(entry.Key) && parameters.Contains(entry.Key, StringComparer.Ordinal));
    }
    private static string? ValuePresenceError(string name, string[] parameters, JsonFieldValidationContext context, bool missing, object? value)
    {
        if (IsConsentPresence(name))
        {
            if (parameters.Length < 1) throw new ArgumentException($"Validation rule {name} requires at least 1 parameters.");
            var flag = NativePlain(context.GetNativeValue(parameters[0]));
            var accepted = name.EndsWith("_accepted", StringComparison.Ordinal);
            var matchesConsent = NativeAcceptance(flag, accepted);
            if (!matchesConsent) return null;
            var required = name.StartsWith("required_", StringComparison.Ordinal);
            if (IsEmptyNative(value) != required) return null;
            return $"The :attribute field is {(required ? "required" : "prohibited")} when :other is {(accepted ? "accepted" : "declined")}.";
        }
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
            "accepted_if" when !NativeAcceptance(value, true) => "The :attribute field must be accepted when :other is :value.",
            "declined_if" when !NativeAcceptance(value, false) => "The :attribute field must be declined when :other is :value.",
            _ => null
        };
    }
}
