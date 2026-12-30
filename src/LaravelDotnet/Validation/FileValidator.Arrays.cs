using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

internal sealed partial class FilePolicy
{
    private static bool IsArrayShape(string name) => name is "list" or "array_keys" or "required_array_keys" or "in_array_keys";
    private static string? ArrayShapeError(string name, object? value, string[] parameters)
    {
        if (name == "array_keys" && parameters.Length == 0) throw new ArgumentException("Validation rule array_keys requires at least 1 parameters.");
        var array = Arr.Accessible(value);
        var valid = array && (name switch
        {
            "list" => Arr.IsList(value!),
            "array_keys" => NativeArray(value, parameters),
            "required_array_keys" => parameters.All(key => JsonValidator.VisibleArrayKey(key) && Arr.Exists(value, key)),
            _ => parameters.Any(key => JsonValidator.VisibleArrayKey(key) && Arr.Exists(value, key))
        });
        if (valid) return null;
        return name switch
        {
            "list" => "The :attribute field must be a list.",
            "array_keys" => "The :attribute field must only contain the following keys: :values.",
            "required_array_keys" => "The :attribute field must contain entries for: :values.",
            _ => "The :attribute field must contain at least one of the following keys: :values."
        };
    }
}
