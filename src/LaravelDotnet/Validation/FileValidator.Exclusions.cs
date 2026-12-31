using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Validation;

internal sealed partial class FilePolicy
{
    private static bool IsNativeExclusion(string name) => name is "exclude" or "exclude_if" or "exclude_unless" or "exclude_with" or "exclude_without";

    private static bool ShouldExcludeNative(string name, string[] parameters, JsonFieldValidationContext context)
    {
        if (name == "exclude") return true;
        var required = name is "exclude_if" or "exclude_unless" ? 2 : 1;
        if (parameters.Length < required) throw new ArgumentException($"Validation rule {name} requires at least {required} parameters.");
        if (name == "exclude_with") return context.HasNativeValue(parameters[0]);
        if (name == "exclude_without") return parameters.Any(reference => !context.HasNativeValue(reference) || IsEmptyNative(NativePlain(context.GetNativeValue(reference))));
        var reference = parameters[0];
        if (name == "exclude_if" && !context.HasNativeValue(reference)) return false;
        var other = NativePlain(context.GetNativeValue(reference));
        var boolean = other is bool || context.NativeHasBooleanRule(reference);
        var matches = parameters.Skip(1).Any(parameter =>
        {
            object? candidate = boolean && parameter is "true" or "false" ? parameter == "true" : parameter;
            if (other is null && candidate is string text && text.Equals("null", StringComparison.OrdinalIgnoreCase)) candidate = null;
            if (other is IFormFile && candidate is not bool) return false;
            return Arr.ValuesEqual(other, candidate, strict: other is null or bool);
        });
        return matches == (name == "exclude_if");
    }
}
